using NightPlanner.Domain.Common;
using NightPlanner.Scheduling;

namespace NightPlanner.Infrastructure.Seeding;

/// <summary>
/// Where the deliberately placed hard cases are. Deterministic (ids are generated explicitly), so tests, the CLI
/// log and the dev endpoint can point at concrete rows; the expected reasons are reused by the day-4 rule tests.
/// </summary>
public sealed record SeedManifest
{
    public required SeedParameters Parameters { get; init; }

    /// <summary>Nights whose [Start, End) contains a UTC midnight.</summary>
    public required IReadOnlyList<long> NightsAcrossUtcMidnight { get; init; }

    /// <summary>Nights whose NightDate differs from the UTC date of Start (night starts after UTC midnight).</summary>
    public required IReadOnlyList<long> NightsStartingOnNextUtcDate { get; init; }

    /// <summary>Hours within a night when the site is closed (humidity &gt; 85 %).</summary>
    public required IReadOnlyList<NightInterval> ClosureEpisodes { get; init; }

    /// <summary>Nights closed in every forecast hour (wind &gt; 15 m/s).</summary>
    public required IReadOnlyList<long> NightsClosedAllNight { get; init; }

    /// <summary>Whole hours inside a night that deliberately have no forecast row.</summary>
    public required IReadOnlyList<NightInterval> ForecastGaps { get; init; }

    /// <summary>Nights without any forecast row (also listed in <see cref="ForecastGaps"/>).</summary>
    public required IReadOnlyList<long> NightsWithoutForecast { get; init; }

    /// <summary>OB ids in dependency order (each depends on the previous one).</summary>
    public required IReadOnlyList<IReadOnlyList<long>> Chains { get; init; }

    public required IReadOnlyList<long> LongChain { get; init; }

    /// <summary>[top, left, right, bottom]: left and right depend on top, bottom depends on both.</summary>
    public required IReadOnlyList<IReadOnlyList<long>> Diamonds { get; init; }

    /// <summary>Edges whose lag is longer than 12 h, so the successor lands on a later night.</summary>
    public required IReadOnlyList<DependencyEdge> CrossNightLagEdges { get; init; }

    /// <summary>Edges whose predecessor is already Completed (I8 "completed" path).</summary>
    public required IReadOnlyList<DependencyEdge> CompletedPredecessorEdges { get; init; }

    public required IReadOnlyList<UnplaceableOb> UnplaceableObs { get; init; }

    public required IReadOnlyList<QuotaCase> QuotaCases { get; init; }

    /// <summary>OB whose duration equals the length of one visibility window, fully inside a clean night.</summary>
    public required WindowFit DurationEqualsWindow { get; init; }

    public required IReadOnlyList<long> TimeCriticalObs { get; init; }

    /// <summary>Time-critical OBs with EarliestStart == LatestStart.</summary>
    public required IReadOnlyList<long> ZeroWidthTimeCriticalObs { get; init; }

    /// <summary>Instruments that exist (and satisfy some OBs) but are never installed.</summary>
    public required IReadOnlyList<long> NeverInstalledInstruments { get; init; }
}

public sealed record NightInterval(long SiteId, long NightId, TimeInterval Interval);

public sealed record DependencyEdge(long PredecessorId, long SuccessorId, int LagMinutes);

public enum UnplaceableKind
{
    NeverVisible = 1,
    LongerThanAnyWindow = 2,
    CloudLimitBelowEveryForecast = 3,
    SeeingLimitBelowEveryForecast = 4,
    StartRangeOutsideEveryNight = 5,
    NoInstalledInstrument = 6,
}

/// <param name="ExpectedReason">First unscheduled reason (spec M3 order), or null when the OB is not a candidate at all.</param>
public sealed record UnplaceableOb(long ObId, UnplaceableKind Kind, UnscheduledReason? ExpectedReason);

public enum QuotaCaseKind
{
    /// <summary>Remaining = 0.</summary>
    Exhausted = 1,

    /// <summary>0 &lt; Remaining &lt; the shortest possible OB (5 min).</summary>
    BelowShortestOb = 2,

    /// <summary>Remaining equals the duration of <see cref="QuotaCase.ObId"/>: fits exactly (I9 boundary).</summary>
    ExactlyOneOb = 3,
}

public sealed record QuotaCase(long ProgramId, QuotaCaseKind Kind, int RemainingMinutes, long? ObId);

public sealed record WindowFit(long ObId, long VisibilityWindowId, long NightId);
