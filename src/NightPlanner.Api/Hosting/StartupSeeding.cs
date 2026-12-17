using System.Globalization;
using NightPlanner.Infrastructure.Seeding;

namespace NightPlanner.Api.Hosting;

/// <summary>
/// <c>Seed__OnStartup=small:42</c> (optionally <c>:yyyy-MM-dd</c>): seed an empty database when the host starts.
/// A non-empty database is left alone (logged, not an error). Empty value = off; an invalid value stops the host.
/// </summary>
internal static class StartupSeeding
{
    public const string Key = "Seed:OnStartup";

    public static SeedParameters? Read(IConfiguration configuration)
    {
        var value = configuration[Key];
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var parts = value.Trim().Split(':');
        try
        {
            if (parts.Length is < 2 or > 3)
                throw new FormatException("Expected scale:seed[:yyyy-MM-dd].");
            var scale = SeedParameters.ParseScale(parts[0]);
            var seed = long.Parse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture);
            var start = parts.Length == 3
                ? DateOnly.ParseExact(parts[2], "yyyy-MM-dd", CultureInfo.InvariantCulture)
                : SeedParameters.DefaultSemesterStart;
            return new SeedParameters(scale, seed, start);
        }
        catch (FormatException ex)
        {
            throw new InvalidOperationException($"Configuration '{Key}' must be scale:seed[:yyyy-MM-dd], was '{value}'. {ex.Message}", ex);
        }
    }

    public static async Task RunAsync(IServiceProvider services, SeedParameters parameters, CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DatabaseSeeder>().SeedIfEmptyAsync(parameters, cancellationToken);
    }
}
