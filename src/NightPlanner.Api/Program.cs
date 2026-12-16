using NightPlanner.Api.Features.ServiceInfo;
using NightPlanner.Api.Hosting;
using NightPlanner.Infrastructure;
using NightPlanner.Infrastructure.Persistence;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddInfrastructure(sp => sp.GetRequiredService<IConfiguration>().GetRequiredConnectionString());
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<NightPlannerDbContext>("database", tags: [HealthEndpoints.ReadyTag]);

var app = builder.Build();

// Fail fast on missing configuration instead of on the first request.
app.Configuration.GetRequiredConnectionString();

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("NightPlanner.Startup");
    await DatabaseMigrator.MigrateAsync(app.Services, logger, app.Lifetime.ApplicationStopping);
}

if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
    app.MapOpenApiWithSwaggerUi();

app.MapHealthEndpoints();
app.MapServiceInfoEndpoints();

await app.RunAsync();
