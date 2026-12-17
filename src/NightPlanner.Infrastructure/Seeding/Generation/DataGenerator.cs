using NightPlanner.Domain.Common;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Programs;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Targets;
using NightPlanner.Domain.Weather;

namespace NightPlanner.Infrastructure.Seeding.Generation;

/// <summary>
/// Deterministic test-data generator (spec M1). Pure: builds domain objects in memory through their constructors
/// and transitions (so every domain invariant applies), assigns ids explicitly, never reads the clock and uses only
/// integer / basic IEEE arithmetic (no transcendental functions, whose last bit may differ between machines).
/// Persisting is <see cref="SeedWriter"/>'s job.
/// </summary>
internal sealed partial class DataGenerator
{
    // Hard-case nights per site (night index within the site; offset by 7 per site in medium so dates differ).
    internal const int CleanNight = 1;
    internal const int ClosureNight = 2;
    internal const int GapNight = 3;
    internal const int ClosedAllNight = 5;
    internal const int NoForecastNight = 6;

    private readonly SeedParameters _parameters;
    private readonly ScaleProfile _profile;
    private readonly long _seed;

    private readonly List<SiteSpec> _sites = [];
    private readonly List<Telescope> _telescopes = [];
    private readonly List<int> _telescopePorts = [];
    private readonly List<List<Night>> _nightsBySite = [];
    private readonly List<Night> _nights = [];
    private readonly List<InstrumentSpec> _instruments = [];
    private readonly List<InstrumentInstallation> _installations = [];
    private readonly List<ScienceProgram> _programs = [];
    private readonly List<TargetSpec> _targets = [];
    private readonly List<VisibilityWindow> _windows = [];
    private readonly List<ObservationBlock> _obs = [];
    private readonly List<Dependency> _dependencies = [];
    private readonly List<ForecastInterval> _forecasts = [];

    private DataGenerator(SeedParameters parameters)
    {
        _parameters = parameters;
        _profile = ScaleProfile.For(parameters.Scale);
        _seed = parameters.Seed;
    }

    public static SeedData Generate(SeedParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        var generator = new DataGenerator(parameters);
        return generator.Run();
    }

    private SeedData Run()
    {
        GenerateSites();
        GenerateNights();
        GenerateInstruments();
        GenerateInstallations();
        var weather = GenerateForecasts();
        var quotaPlan = GeneratePrograms();
        GenerateTargets();
        GenerateVisibilityWindows();
        var observations = GenerateObservationBlocks(quotaPlan);
        var dependencies = GenerateDependencies(observations);

        var manifest = new SeedManifest
        {
            Parameters = _parameters,
            NightsAcrossUtcMidnight = _nights
                .Where(n => n.Interval.Start.Date < n.Interval.End.AddTicks(-1).Date).Select(n => n.Id).ToList(),
            NightsStartingOnNextUtcDate = _nights
                .Where(n => DateOnly.FromDateTime(n.Interval.Start) != n.NightDate).Select(n => n.Id).ToList(),
            ClosureEpisodes = weather.ClosureEpisodes,
            NightsClosedAllNight = weather.NightsClosedAllNight,
            ForecastGaps = weather.Gaps,
            NightsWithoutForecast = weather.NightsWithoutForecast,
            Chains = dependencies.Chains,
            LongChain = dependencies.LongChain,
            Diamonds = dependencies.Diamonds,
            CrossNightLagEdges = dependencies.CrossNightLagEdges,
            CompletedPredecessorEdges = dependencies.CompletedPredecessorEdges,
            UnplaceableObs = observations.Unplaceable,
            QuotaCases = observations.QuotaCases,
            DurationEqualsWindow = observations.DurationEqualsWindow,
            TimeCriticalObs = observations.TimeCritical,
            ZeroWidthTimeCriticalObs = observations.ZeroWidthTimeCritical,
            NeverInstalledInstruments = _instruments.Where(i => i.NeverInstalled).Select(i => i.Instrument.Id).ToList(),
        };

        return new SeedData
        {
            Sites = _sites.Select(s => s.Site).ToList(),
            Telescopes = _telescopes,
            Nights = _nights,
            Instruments = _instruments.Select(i => i.Instrument).ToList(),
            Installations = _installations,
            Programs = _programs,
            Targets = _targets.Select(t => t.Target).ToList(),
            VisibilityWindows = _windows,
            CadenceSeries = [],
            ObservationBlocks = _obs,
            Dependencies = _dependencies,
            Forecasts = _forecasts,
            Manifest = manifest,
            Latent = new LatentAttributes(
                _targets.Select(t => t.RaMilliDeg).ToList(),
                _targets.Select(t => t.DecMilliDeg).ToList(),
                _telescopePorts),
        };
    }

    private SeedRandom Rng(string stream, long index = 0) => SeedRandom.For(_seed, stream, index);

    /// <summary>Night index of a hard case for a site: small has one site; medium spreads sites a week apart.</summary>
    internal static int HardCaseNight(int siteIndex, int baseIndex) => baseIndex + (7 * siteIndex);

    private static DateTime Utc(DateOnly date) => date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    private sealed record SiteSpec(Site Site, string Code, int LongitudeDeg, int LatitudeDeg, List<Telescope> Telescopes);

    private sealed record InstrumentSpec(
        Instrument Instrument,
        int SiteIndex,
        InstrumentKind Kind,
        bool AlwaysInstalled,
        bool NeverInstalled,
        int? PortableToSiteIndex);

    private enum InstrumentKind
    {
        Imager = 1,
        Spectrograph = 2,
        Polarimeter = 3,
    }

    private sealed record TargetSpec(Target Target, ScienceProgram Owner, int[] SiteIndexes, int RaMilliDeg, int DecMilliDeg)
    {
        public List<VisibilityWindow> Windows { get; } = [];
    }
}
