using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.Extensions.Logging;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Programs;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Targets;
using NightPlanner.Domain.Weather;
using NightPlanner.Infrastructure.Persistence;
using Npgsql;

namespace NightPlanner.Infrastructure.Seeding;

/// <summary>
/// Writes generated data with PostgreSQL binary COPY (explicit ids), table by table in foreign-key order, inside the
/// caller's transaction; then moves every identity sequence past the inserted ids so later inserts cannot collide.
/// Rows of every table are in primary-key order, so the same list also defines canonical dumps.
/// <para>
/// Foreign keys of the written tables are dropped for the copy and re-created afterwards under the same names.
/// PostgreSQL checks an FK row by row on insert (216k visibility windows: 8.3 s) but validates a newly added FK in
/// one set-based pass (0.05 s). Re-creating validates every row, so a dangling reference still fails the seed and
/// the transaction rolls everything back, including the dropped constraints.
/// </para>
/// </summary>
internal static class SeedWriter
{
    public static IReadOnlyList<(Type Type, Func<SeedData, IEnumerable<object>> Rows)> Tables { get; } =
    [
        (typeof(Site), d => d.Sites),
        (typeof(Telescope), d => d.Telescopes),
        (typeof(Night), d => d.Nights),
        (typeof(Instrument), d => d.Instruments),
        (typeof(InstrumentCompatibility), d => d.Instruments.SelectMany(i => i.Compatibilities)
            .OrderBy(c => c.InstrumentId).ThenBy(c => c.TelescopeId)),
        (typeof(InstrumentInstallation), d => d.Installations),
        (typeof(ScienceProgram), d => d.Programs),
        (typeof(Target), d => d.Targets),
        (typeof(VisibilityWindow), d => d.VisibilityWindows),
        (typeof(CadenceSeries), d => d.CadenceSeries),
        (typeof(ObservationBlock), d => d.ObservationBlocks),
        (typeof(Dependency), d => d.Dependencies.OrderBy(x => x.PredecessorId).ThenBy(x => x.SuccessorId)),
        (typeof(ForecastInterval), d => d.Forecasts),
    ];

    public static async Task WriteAsync(NightPlannerDbContext db, SeedData data, ILogger logger, CancellationToken cancellationToken)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        var tables = Tables.Select(t => EntityTableMap.For(db.Model, t.Type).Table).Distinct().ToArray();
        var foreignKeys = await ReadForeignKeysAsync(connection, tables, cancellationToken);
        foreach (var fk in foreignKeys)
            await ExecuteAsync(connection, $"ALTER TABLE {fk.Table} DROP CONSTRAINT {Quote(fk.Name)}", cancellationToken);

        foreach (var (type, rows) in Tables)
        {
            var started = Stopwatch.GetTimestamp();
            var map = EntityTableMap.For(db.Model, type);
            var count = await CopyAsync(connection, map, rows(data), cancellationToken);
            if (map.IdentityColumn is { } identity)
                await ResetIdentityAsync(connection, map.Table, identity, cancellationToken);
            logger.LogDebug("Copied {Rows} rows into {Table} in {ElapsedMs} ms",
                count, map.Table, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        var validating = Stopwatch.GetTimestamp();
        foreach (var fk in foreignKeys)
            await ExecuteAsync(connection, $"ALTER TABLE {fk.Table} ADD CONSTRAINT {Quote(fk.Name)} {fk.Definition}", cancellationToken);
        logger.LogDebug("Re-created and validated {ForeignKeys} foreign keys in {ElapsedMs} ms",
            foreignKeys.Count, (long)Stopwatch.GetElapsedTime(validating).TotalMilliseconds);
    }

    private sealed record ForeignKey(string Table, string Name, string Definition);

    /// <summary>FKs declared on the given tables, from the catalog (exact definitions, including ON DELETE).</summary>
    private static async Task<List<ForeignKey>> ReadForeignKeysAsync(
        NpgsqlConnection connection, string[] tables, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT c.conrelid::regclass::text, c.conname, pg_get_constraintdef(c.oid) FROM pg_constraint c " +
            "WHERE c.contype = 'f' AND c.conrelid = ANY(@tables::regclass[]) ORDER BY 1, 2", connection);
        command.Parameters.AddWithValue("tables", tables);
        var result = new List<ForeignKey>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            result.Add(new ForeignKey(reader.GetString(0), reader.GetString(1), reader.GetString(2)));
        return result;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    /// <summary>Every table of the model, for <c>--reset</c>.</summary>
    public static IReadOnlyList<string> AllTables(IModel model) =>
        model.GetEntityTypes().Select(e => e.GetTableName()).OfType<string>().Distinct().Order(StringComparer.Ordinal).ToList();

    private static async Task<int> CopyAsync(NpgsqlConnection connection, EntityTableMap map, IEnumerable<object> rows, CancellationToken cancellationToken)
    {
        var columns = string.Join(", ", map.Columns.Select(c => Quote(c.Name)));
        await using var importer = await connection.BeginBinaryImportAsync(
            $"COPY {Quote(map.Table)} ({columns}) FROM STDIN (FORMAT BINARY)", cancellationToken);
        var count = 0;
        foreach (var row in rows)
        {
            count++;
            await importer.StartRowAsync(cancellationToken);
            for (var c = 0; c < map.Columns.Count; c++)
            {
                var value = map.Columns[c].Read(row);
                if (value is null)
                    await importer.WriteNullAsync(cancellationToken);
                else
                    await importer.WriteAsync(value, map.Columns[c].StoreType, cancellationToken);
            }
        }
        await importer.CompleteAsync(cancellationToken);
        return count;
    }

    private static async Task ResetIdentityAsync(NpgsqlConnection connection, string table, string column, CancellationToken cancellationToken)
    {
        // setval(…, max + 1, false): the next generated id is max + 1 (or 1 for an empty table).
        var sql = $"SELECT setval(pg_get_serial_sequence('{Quote(table)}', '{column}'), " +
                  $"COALESCE((SELECT MAX({Quote(column)}) FROM {Quote(table)}), 0) + 1, false)";
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteScalarAsync(cancellationToken);
    }

    internal static string Quote(string identifier)
    {
        Debug.Assert(!identifier.Contains('"', StringComparison.Ordinal));
        return $"\"{identifier}\"";
    }
}
