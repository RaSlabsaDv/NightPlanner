using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace NightPlanner.Infrastructure.Persistence;

public static class DatabaseMigrator
{
    /// <summary>
    /// Applies pending EF migrations. Failures are logged and rethrown: a host that cannot migrate must not start.
    /// </summary>
    public static async Task MigrateAsync(IServiceProvider services, ILogger logger, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NightPlannerDbContext>();
        var started = Stopwatch.GetTimestamp();
        logger.LogInformation("Database migration started");
        try
        {
            await db.Database.MigrateAsync(cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "Database migration failed after {ElapsedMs} ms",
                (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
            throw;
        }
        logger.LogInformation("Database migration finished in {ElapsedMs} ms",
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
    }
}
