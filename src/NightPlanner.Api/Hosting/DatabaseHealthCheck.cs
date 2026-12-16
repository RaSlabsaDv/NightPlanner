using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NightPlanner.Infrastructure.Persistence;
using Npgsql;

namespace NightPlanner.Api.Hosting;

/// <summary>
/// Readiness: the database accepts a connection. Npgsql ignores cancellation while waiting for the server's first
/// reply, so the health-check timeout alone cannot bound a black-holed host; the probe therefore connects with its
/// own Npgsql connect/command timeouts (the app's connection string is otherwise unchanged).
/// </summary>
internal sealed class DatabaseHealthCheck(NightPlannerDbContext db) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken)
    {
        var seconds = (int)Math.Ceiling(HealthEndpoints.DatabaseCheckTimeout.TotalSeconds);
        var connectionString = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString())
        {
            Timeout = seconds,
            CommandTimeout = seconds,
            Pooling = false, // every probe proves a fresh connection is possible
        }.ConnectionString;
        // Safe because the context is scoped to this probe. If DbContext pooling is ever enabled, this would leak
        // into pooled instances: switch to a plain NpgsqlConnection then.
        db.Database.SetConnectionString(connectionString);

        return await db.Database.CanConnectAsync(cancellationToken)
            ? HealthCheckResult.Healthy()
            : new HealthCheckResult(context.Registration.FailureStatus, "Database is not reachable.");
    }
}
