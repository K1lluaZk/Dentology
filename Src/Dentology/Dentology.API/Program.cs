using Dentology.API.Middleware;
using Dentology.Persistence;
using Dentology.Persistence.Context;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

const string ClientCorsPolicy = "Client";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];

builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddGlobalErrorHandling();
var connectionString = builder.Configuration.GetConnectionString("Dentology")
    ?? throw new InvalidOperationException("Connection string 'Dentology' is not configured.");
builder.Services.AddPersistence(connectionString);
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
    app.MapOpenApi();

    // Local SQLite database: apply pending migrations on startup.
    // EF Core 11 throws if the assembly has no migrations at all, so skip until the first one exists.
    using var scope = app.Services.CreateScope();
    var database = scope.ServiceProvider.GetRequiredService<DentologyDbContext>().Database;
    if (database.GetMigrations().Any())
    {
        await database.MigrateAsync();
    }
}

app.UseHttpsRedirection();
app.UseCors(ClientCorsPolicy);
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllers();

await app.RunAsync();
