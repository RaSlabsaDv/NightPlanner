using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Programs;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Targets;
using NightPlanner.Domain.Weather;

namespace NightPlanner.Infrastructure.Seeding;

/// <summary>Generated domain objects (all with explicit ids, in id order) plus the hard-case manifest.</summary>
public sealed class SeedData
{
    public required IReadOnlyList<Site> Sites { get; init; }
    public required IReadOnlyList<Telescope> Telescopes { get; init; }
    public required IReadOnlyList<Night> Nights { get; init; }
    public required IReadOnlyList<Instrument> Instruments { get; init; }
    public required IReadOnlyList<InstrumentInstallation> Installations { get; init; }
    public required IReadOnlyList<ScienceProgram> Programs { get; init; }
    public required IReadOnlyList<Target> Targets { get; init; }
    public required IReadOnlyList<VisibilityWindow> VisibilityWindows { get; init; }
    public required IReadOnlyList<CadenceSeries> CadenceSeries { get; init; }
    public required IReadOnlyList<ObservationBlock> ObservationBlocks { get; init; }
    public required IReadOnlyList<Dependency> Dependencies { get; init; }
    public required IReadOnlyList<ForecastInterval> Forecasts { get; init; }
    public required SeedManifest Manifest { get; init; }

    /// <summary>
    /// Attributes generated now but stored on their milestone day (M11 coordinates, M13 ports). They already shape
    /// today's data (windows follow the coordinates, installations respect the ports), so storing them later keeps
    /// everything consistent without changing existing output.
    /// </summary>
    internal LatentAttributes Latent { get; init; } = null!;

    /// <summary>Rows per entity, for logs and the dev endpoint.</summary>
    public IReadOnlyDictionary<string, int> Counts() => new SortedDictionary<string, int>(StringComparer.Ordinal)
    {
        ["sites"] = Sites.Count,
        ["telescopes"] = Telescopes.Count,
        ["nights"] = Nights.Count,
        ["instruments"] = Instruments.Count,
        ["instrument_installations"] = Installations.Count,
        ["programs"] = Programs.Count,
        ["targets"] = Targets.Count,
        ["visibility_windows"] = VisibilityWindows.Count,
        ["cadence_series"] = CadenceSeries.Count,
        ["observation_blocks"] = ObservationBlocks.Count,
        ["dependencies"] = Dependencies.Count,
        ["forecast_intervals"] = Forecasts.Count,
    };
}

/// <summary>RA/Dec in milli-degrees per target id; ports per telescope id. Indexed by id − 1.</summary>
internal sealed record LatentAttributes(
    IReadOnlyList<int> TargetRaMilliDeg,
    IReadOnlyList<int> TargetDecMilliDeg,
    IReadOnlyList<int> TelescopePorts);
