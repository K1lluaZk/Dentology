using Dentology.API.Auth;
using Dentology.API.Hubs;
using Dentology.API.Middleware;
using Dentology.API.Setup;
using Dentology.Application;
using Dentology.Application.Scheduling;
using Dentology.Contracts.Dtos.Scheduling;
using Dentology.Infrastructure;
using Dentology.Persistence;
using Dentology.Persistence.Context;

var builder = WebApplication.CreateBuilder(args);

const string ClientCorsPolicy = "Client";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddGlobalErrorHandling();
var connectionString = builder.Configuration.GetConnectionString("Dentology")
    ?? throw new InvalidOperationException("Connection string 'Dentology' is not configured.");
builder.AddDentologyAuthentication();
builder.Services.AddPersistence(connectionString);
builder.Services.AddInfrastructure();
builder.Services.AddApplication();
builder.Services.AddSignalR();
builder.Services.AddScoped<IScheduleNotifier, SignalRScheduleNotifier>();
builder.Services.AddHealthChecks().AddDbContextCheck<DentologyDbContext>("database");
builder.Services.AddCors(options => options.AddPolicy(ClientCorsPolicy, policy => policy
    .WithOrigins(allowedOrigins)
    .AllowAnyHeader()
    .AllowAnyMethod()
    .AllowCredentials()));

var app = builder.Build();

app.UseGlobalErrorHandling();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();

    // Local SQLite database: create it if missing, apply pending migrations, add demo data.
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<DentologyDbContext>().Database.InitializeAsync();
    await DevelopmentDataSeeder.SeedAsync(scope.ServiceProvider, app.Configuration, app.Logger);
}

app.UseHttpsRedirection();
app.UseCors(ClientCorsPolicy);
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health").AllowAnonymous();
// Every API endpoint needs a signed-in user unless it says [AllowAnonymous].
app.MapControllers().RequireAuthorization();
app.MapHub<ScheduleHub>(ScheduleHubContract.Path).RequireAuthorization();

await app.RunAsync();
