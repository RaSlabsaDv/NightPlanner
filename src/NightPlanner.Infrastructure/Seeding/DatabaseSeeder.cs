using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NightPlanner.Infrastructure.Persistence;
using NightPlanner.Infrastructure.Seeding.Generation;
using Npgsql;

namespace NightPlanner.Infrastructure.Seeding;

/// <summary>Generates data for the given parameters and writes it in one transaction.</summary>
public sealed class DatabaseSeeder(NightPlannerDbContext db, ILogger<DatabaseSeeder> logger)
{
    /// <summary>Seeds the database. Throws <see cref="DatabaseNotEmptyException"/> unless it is empty or <paramref name="reset"/> is set.</summary>
    public async Task<SeedResult> SeedAsync(SeedParameters parameters, bool reset, CancellationToken cancellationToken) =>
        await SeedCoreAsync(parameters, reset, skipIfNotEmpty: false, cancellationToken)
        ?? throw new UnreachableException();

    /// <summary>Seeds only an empty database; otherwise logs that it skipped and returns null (startup seeding).</summary>
    public Task<SeedResult?> SeedIfEmptyAsync(SeedParameters parameters, CancellationToken cancellationToken) =>
        SeedCoreAsync(parameters, reset: false, skipIfNotEmpty: true, cancellationToken);

    private async Task<SeedResult?> SeedCoreAsync(
        SeedParameters parameters, bool reset, bool skipIfNotEmpty, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var data = DataGenerator.Generate(parameters);
        var generationMs = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;

        var writeStarted = Stopwatch.GetTimestamp();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        // Serializes concurrent seeders (e.g. startup seeding and the CLI): the emptiness check and the inserts
        // happen under the same lock.
        await ExecuteAsync(connection, "LOCK TABLE sites IN EXCLUSIVE MODE", cancellationToken);

        if (reset)
        {
            var tables = string.Join(", ", SeedWriter.AllTables(db.Model).Select(SeedWriter.Quote));
            await ExecuteAsync(connection, $"TRUNCATE {tables} RESTART IDENTITY CASCADE", cancellationToken);
        }
        else if (await db.Sites.AnyAsync(cancellationToken))
        {
            if (!skipIfNotEmpty)
                throw new DatabaseNotEmptyException();
            logger.LogInformation("Seeding {Parameters} skipped: the database already contains data", parameters);
            return null;
        }

        await SeedWriter.WriteAsync(db, data, logger, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        var writeMs = (long)Stopwatch.GetElapsedTime(writeStarted).TotalMilliseconds;

        var counts = data.Counts();
        logger.LogInformation(
            "Seeded {Parameters} in {ElapsedMs} ms (generation {GenerationMs} ms, write {WriteMs} ms): " +
            "{ObservationBlocks} OBs, {VisibilityWindows} visibility windows, {Forecasts} forecast hours",
            parameters, generationMs + writeMs, generationMs, writeMs,
            counts["observation_blocks"], counts["visibility_windows"], counts["forecast_intervals"]);
        return new SeedResult(parameters, counts, generationMs, writeMs, data.Manifest);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}

public sealed record SeedResult(
    SeedParameters Parameters,
    IReadOnlyDictionary<string, int> Counts,
    long GenerationMs,
    long WriteMs,
    SeedManifest Manifest);

public sealed class DatabaseNotEmptyException()
    : InvalidOperationException("The database already contains data. Use --reset (or reset=true) to replace it.");
