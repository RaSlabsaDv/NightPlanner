using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace NightPlanner.Api.Hosting;

internal static class HealthEndpoints
{
    public const string ReadyTag = "ready";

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
