using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore.Metadata;
using NightPlanner.Infrastructure.Seeding;
using NightPlanner.Infrastructure.Seeding.Generation;
using NightPlanner.IntegrationTests.Infrastructure;

namespace NightPlanner.IntegrationTests.Seeding;

/// <summary>
/// Text dump of generated (or reloaded) data: every table in writer order, rows in primary-key order, provider
/// values formatted invariantly. Uses the same EF-metadata column map as the COPY writer.
/// </summary>
internal static class CanonicalDump
{
    /// <summary>Columns that existed on day 2. Later days add columns/tables; this projection must not change.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Day2Projection = new Dictionary<string, string[]>
    {
        ["sites"] = ["id", "name", "time_zone_id"],
        ["telescopes"] = ["id", "site_id", "name", "change_over_minutes"],
        ["nights"] = ["id", "site_id", "night_date", "start_at", "end_at"],
        ["instruments"] = ["id", "name", "capabilities"],
        ["instrument_compatibilities"] = ["instrument_id", "telescope_id"],
        ["instrument_installations"] = ["id", "night_id", "night_date", "telescope_id", "instrument_id"],
        ["programs"] = ["id", "code", "pi_user_id", "category", "allocated_minutes", "used_minutes", "reserved_minutes"],
        ["targets"] = ["id", "name"],
        ["visibility_windows"] = ["id", "target_id", "night_id", "start_at", "end_at"],
        ["cadence_series"] = ["id", "program_id", "target_id", "state"],
        ["observation_blocks"] =
        [
            "id", "program_id", "target_id", "cadence_series_id", "duration_minutes", "max_cloud_cover_percent",
            "max_seeing_arcsec", "submitted_at", "state", "failure_count", "last_unschedule_reason", "completed_at",
            "cancellation_reason", "cancelled_by_ob_id", "required_capabilities", "earliest_start", "latest_start",
        ],
        ["dependencies"] = ["predecessor_id", "successor_id", "program_id", "lag_minutes"],
        ["forecast_intervals"] =
            ["id", "site_id", "hour_start", "cloud_cover_percent", "seeing_arcsec", "humidity_percent", "wind_speed_mps"],
    };

    private static readonly IModel Model = CreateModel();

    public static string Hash(SeedData data, IReadOnlyDictionary<string, string[]>? projection = null)
    {
        var bytes = Encoding.UTF8.GetBytes(string.Join('\n', Lines(data, projection)));
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    public static IEnumerable<string> Lines(SeedData data, IReadOnlyDictionary<string, string[]>? projection = null)
    {
        foreach (var (type, rows) in SeedWriter.Tables)
        {
            var map = EntityTableMap.For(Model, type);
            var columns = projection is null
                ? map.Columns
                : projection[map.Table].Select(name => map.Columns.Single(c => c.Name == name)).ToList();
            yield return $"# {map.Table} ({string.Join(", ", columns.Select(c => c.Name))})";
            foreach (var row in rows(data))
                yield return string.Join(" | ", columns.Select(c => Format(c.Read(row))));
        }
    }

    private static string Format(object? value) => value switch
    {
        null => "NULL",
        string text => text,
        string[] items => "{" + string.Join(",", items) + "}",
        DateTime time => time.ToString("yyyy-MM-ddTHH:mm:ss.fffffffK", CultureInfo.InvariantCulture),
        DateOnly date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        double number => number.ToString("R", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    private static IModel CreateModel()
    {
        using var context = PostgresFixture.CreateContext("Host=localhost;Database=model-only");
        return context.Model;
    }
}

/// <summary>Generated datasets cached per parameters (medium takes ~0.5 s); determinism tests generate fresh copies.</summary>
internal static class GeneratedData
{
    private static readonly ConcurrentDictionary<SeedParameters, Lazy<SeedData>> Cache = new();

    public static SeedData Get(SeedScale scale, long seed = 42) =>
        Cache.GetOrAdd(Parameters(scale, seed), p => new Lazy<SeedData>(() => DataGenerator.Generate(p))).Value;

    public static SeedParameters Parameters(SeedScale scale, long seed = 42) =>
        new(scale, seed, SeedParameters.DefaultSemesterStart);
}
