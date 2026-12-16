using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace NightPlanner.Api.Hosting;

internal static class HealthEndpoints
{
    public const string ReadyTag = "ready";
    public const string DatabaseCheck = "database";

    /// <summary>Upper bound for the readiness DB check, so a black-holed DB host cannot stall the probe.</summary>
    public static readonly TimeSpan DatabaseCheckTimeout = TimeSpan.FromSeconds(3);

    public static IServiceCollection AddReadinessChecks(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(DatabaseCheck, tags: [ReadyTag]);
        // Outer bound for anything in the check that does honor cancellation; the Npgsql timeouts in
        // DatabaseHealthCheck bound the connect itself.
        services.Configure<HealthCheckServiceOptions>(options =>
        {
            foreach (var registration in options.Registrations)
            {
                if (registration.Name == DatabaseCheck)
                    registration.Timeout = DatabaseCheckTimeout;
            }
        });
        return services;
    }

    /// <summary>
    /// /health/live — the process responds; runs no checks, so a database outage never restarts the API.
    /// /health/ready — every check tagged "ready" (database) is healthy; otherwise 503.
    /// </summary>
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false }).AllowAnonymous();
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = c => c.Tags.Contains(ReadyTag) })
            .AllowAnonymous();
        return app;
    }
}
