using System.Text.Json.Serialization;
using NightPlanner.Api.Features.Dev;
using NightPlanner.Api.Features.ServiceInfo;
using NightPlanner.Api.Hosting;
using NightPlanner.Infrastructure;
using NightPlanner.Infrastructure.Persistence;

// `seed …` is a one-shot command: its arguments are not host configuration.
var isSeedCommand = SeedCommand.IsSeedCommand(args);
var builder = WebApplication.CreateBuilder(isSeedCommand ? [] : args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddInfrastructure(sp => sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString());
builder.Services.AddOpenApi();
builder.Services.AddReadinessChecks();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

var app = builder.Build();

// Fail fast on missing or invalid configuration instead of on the first request.
app.Configuration.GetRequiredConnectionString();
var migrateOnStartup = app.Configuration.GetFlag("Database:MigrateOnStartup");
var openApiEnabled = app.Configuration.GetFlag("OpenApi:Enabled");
var seedOnStartup = StartupSeeding.Read(app.Configuration);

if (isSeedCommand)
    return await SeedCommand.RunAsync(app.Services, args, app.Lifetime.ApplicationStopping);

if (migrateOnStartup)
{
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("NightPlanner.Startup");
    await DatabaseMigrator.MigrateAsync(app.Services, logger, app.Lifetime.ApplicationStopping);
}

if (seedOnStartup is not null)
    await StartupSeeding.RunAsync(app.Services, seedOnStartup, app.Lifetime.ApplicationStopping);

if (app.Environment.IsDevelopment() || openApiEnabled)
    app.MapOpenApiWithSwaggerUi();

app.MapHealthEndpoints();
app.MapServiceInfoEndpoints();
if (app.Environment.IsDevelopment())
    app.MapDevEndpoints();

await app.RunAsync();
return 0;
