using NightPlanner.Api.Features.ServiceInfo;
using NightPlanner.Api.Hosting;
using NightPlanner.Infrastructure;
using NightPlanner.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddInfrastructure(sp => sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString());
builder.Services.AddOpenApi();
builder.Services.AddReadinessChecks();

var app = builder.Build();

// Fail fast on missing or invalid configuration instead of on the first request.
app.Configuration.GetRequiredConnectionString();
var migrateOnStartup = app.Configuration.GetFlag("Database:MigrateOnStartup");
var openApiEnabled = app.Configuration.GetFlag("OpenApi:Enabled");

if (migrateOnStartup)
{
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("NightPlanner.Startup");
    await DatabaseMigrator.MigrateAsync(app.Services, logger, app.Lifetime.ApplicationStopping);
}

if (app.Environment.IsDevelopment() || openApiEnabled)
    app.MapOpenApiWithSwaggerUi();

app.MapHealthEndpoints();
app.MapServiceInfoEndpoints();

await app.RunAsync();
