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

    // Local SQLite database: create it / apply pending migrations on startup.
    using var scope = app.Services.CreateScope();
    await scope.ServiceProvider.GetRequiredService<DentologyDbContext>().Database.MigrateAsync();
}

app.UseHttpsRedirection();
app.UseCors(ClientCorsPolicy);
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapControllers();

await app.RunAsync();
