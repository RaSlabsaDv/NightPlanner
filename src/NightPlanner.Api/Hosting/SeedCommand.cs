using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using NightPlanner.Infrastructure.Persistence;
using NightPlanner.Infrastructure.Seeding;

namespace NightPlanner.Api.Hosting;

/// <summary>
/// <c>dotnet run --project src/NightPlanner.Api -- seed [--scale small|medium] [--seed N] [--start yyyy-MM-dd]
/// [--reset] [--manifest file.json]</c>: applies migrations, seeds, exits (the web server is not started).
/// </summary>
internal static class SeedCommand
{
    public const string Name = "seed";

    public const string Usage =
        "Usage: seed [--scale small|medium] [--seed N] [--start yyyy-MM-dd] [--reset] [--manifest file.json]\n" +
        "  Defaults: --scale small --seed 42 --start 2027-01-04. Refuses a non-empty database unless --reset.";

    public static bool IsSeedCommand(IReadOnlyList<string> args) => args.Count > 0 && args[0] == Name;

    internal sealed record Options(SeedParameters Parameters, bool Reset, string? ManifestPath);

    /// <summary>Parses the arguments after <c>seed</c>; throws <see cref="FormatException"/> with a readable message.</summary>
    internal static Options Parse(IReadOnlyList<string> args)
    {
        var scale = SeedScale.Small;
        var seed = 42L;
        var start = SeedParameters.DefaultSemesterStart;
        var reset = false;
        string? manifest = null;

        for (var i = 0; i < args.Count; i++)
        {
            string Value() => i + 1 < args.Count ? args[++i] : throw new FormatException($"Missing value for {args[i]}.");
            switch (args[i])
            {
                case "--scale":
                    scale = SeedParameters.ParseScale(Value());
                    break;
                case "--seed":
                    var seedText = Value();
                    seed = long.TryParse(seedText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var s)
                        ? s : throw new FormatException($"--seed must be an integer, was '{seedText}'.");
                    break;
                case "--start":
                    var startText = Value();
                    start = DateOnly.TryParseExact(startText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d)
                        ? d : throw new FormatException($"--start must be yyyy-MM-dd, was '{startText}'.");
                    break;
                case "--reset":
                    reset = true;
                    break;
                case "--manifest":
                    manifest = Value();
                    break;
                default:
                    throw new FormatException($"Unknown argument '{args[i]}'.");
            }
        }
        return new Options(new SeedParameters(scale, seed, start), reset, manifest);
    }

    /// <returns>0 on success, 1 on failure (including a non-empty database), 2 on invalid arguments.</returns>
    public static async Task<int> RunAsync(IServiceProvider services, IReadOnlyList<string> args, CancellationToken cancellationToken)
    {
        Options options;
        try
        {
            options = Parse(args.Skip(1).ToList());
        }
        catch (FormatException ex)
        {
            await Console.Error.WriteLineAsync($"{ex.Message}\n{Usage}");
            return 2;
        }

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger("NightPlanner.Seed");
        SeedResult result;
        try
        {
            await DatabaseMigrator.MigrateAsync(services, logger, cancellationToken);
            await using var scope = services.CreateAsyncScope();
            var seeder = scope.ServiceProvider.GetRequiredService<DatabaseSeeder>();
            result = await seeder.SeedAsync(options.Parameters, options.Reset, cancellationToken);
        }
        catch (DatabaseNotEmptyException ex)
        {
            logger.LogError("{Message}", ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // CLI boundary: report and exit 1 as documented, instead of crashing with an unhandled exception.
            logger.LogCritical(ex, "Seeding {Parameters} failed", options.Parameters);
            return 1;
        }

        if (options.ManifestPath is { } path)
        {
            await using var file = File.Create(path);
            await JsonSerializer.SerializeAsync(file, result, ManifestJson, cancellationToken);
            logger.LogInformation("Seed manifest written to {ManifestPath}", path);
        }
        return 0;
    }

    private static readonly JsonSerializerOptions ManifestJson = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };
}
