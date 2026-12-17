using System.Globalization;

namespace NightPlanner.Infrastructure.Seeding;

public enum SeedScale
{
    Small = 1,
    Medium = 2,
}

/// <summary>Everything the generated data depends on. Same parameters → byte-identical data, including ids.</summary>
public sealed record SeedParameters(SeedScale Scale, long Seed, DateOnly SemesterStart)
{
    /// <summary>Fixed default (not "today"), so data is reproducible from its parameters alone. Override with --start.</summary>
    public static readonly DateOnly DefaultSemesterStart = new(2027, 1, 4);

    public static SeedScale ParseScale(string value) => value.Trim().ToLowerInvariant() switch
    {
        "small" => SeedScale.Small,
        "medium" => SeedScale.Medium,
        _ => throw new FormatException($"Unknown scale '{value}'. Expected 'small' or 'medium'."),
    };

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Scale.ToString().ToLowerInvariant()}:{Seed} from {SemesterStart:yyyy-MM-dd}");
}

/// <summary>Volumes per scale (spec M1) and the knobs derived from them.</summary>
internal sealed record ScaleProfile(
    int[] TelescopesPerSite,
    int InstrumentsPerSite,
    int Programs,
    int ObservationBlocks,
    int Nights,
    int Targets,
    int PrincipalInvestigators,
    int GeneralHistoryObs,
    int Chains,
    int Diamonds,
    int LongChainLength,
    int CompletedRootEdges,
    int CrossNightLagEdges,
    int TwoSiteTargetPercent)
{
    public int Sites => TelescopesPerSite.Length;

    public static ScaleProfile For(SeedScale scale) => scale switch
    {
        SeedScale.Small => new([2], 4, 5, 60, 7, 15, 2, 2, 1, 1, 5, 1, 1, 0),
        SeedScale.Medium => new([3, 3, 2], 4, 60, 20_000, 90, 3_000, 20, 400, 400, 100, 30, 20, 20, 10),
        _ => throw new ArgumentOutOfRangeException(nameof(scale), scale, null),
    };
}
