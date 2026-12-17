using NightPlanner.Domain.Common;
using NightPlanner.Domain.Observations;
using NightPlanner.Infrastructure.Seeding;

namespace NightPlanner.IntegrationTests.Seeding;

public sealed class GeneratorVolumeTests
{
    [Theory]
    [InlineData(SeedScale.Small, 1, 2, 4, 5, 60, 7)]
    [InlineData(SeedScale.Medium, 3, 8, 12, 60, 20_000, 90)]
    public void Generate_VolumesMatchSpecM1(SeedScale scale, int sites, int telescopes, int instruments, int programs, int obs, int nights)
    {
        var data = GeneratedData.Get(scale);

        Assert.Equal(
            (sites, telescopes, instruments, programs, obs, sites * nights),
            (data.Sites.Count, data.Telescopes.Count, data.Instruments.Count, data.Programs.Count,
                data.ObservationBlocks.Count, data.Nights.Count));
        Assert.All(data.Sites, s => Assert.Equal(nights, data.Nights.Count(n => n.SiteId == s.Id)));
    }

    [Theory]
    [InlineData(SeedScale.Small, 15, 30, 300, 40, 200)]
    [InlineData(SeedScale.Medium, 3_000, 150_000, 300_000, 2_500, 4_500)]
    public void Generate_BigTablesStayWithinEstimates(SeedScale scale, int targets, int minWindows, int maxWindows, int minForecasts, int maxForecasts)
    {
        var data = GeneratedData.Get(scale);

        Assert.Equal(targets, data.Targets.Count);
        Assert.InRange(data.VisibilityWindows.Count, minWindows, maxWindows);
        Assert.InRange(data.Forecasts.Count, minForecasts, maxForecasts);
    }

    [Theory]
    [InlineData(SeedScale.Small)]
    [InlineData(SeedScale.Medium)]
    public void Generate_IdsAreSequentialFromOne(SeedScale scale)
    {
        var data = GeneratedData.Get(scale);

        AssertSequential(data.Sites.Select(x => x.Id));
        AssertSequential(data.Telescopes.Select(x => x.Id));
        AssertSequential(data.Nights.Select(x => x.Id));
        AssertSequential(data.Instruments.Select(x => x.Id));
        AssertSequential(data.Installations.Select(x => x.Id));
        AssertSequential(data.Programs.Select(x => x.Id));
        AssertSequential(data.Targets.Select(x => x.Id));
        AssertSequential(data.VisibilityWindows.Select(x => x.Id));
        AssertSequential(data.ObservationBlocks.Select(x => x.Id));
        AssertSequential(data.Forecasts.Select(x => x.Id));
    }

    [Theory]
    [InlineData(SeedScale.Small)]
    [InlineData(SeedScale.Medium)]
    public void Generate_EveryTargetHasAnOb(SeedScale scale)
    {
        var data = GeneratedData.Get(scale);
        var targetsWithObs = data.ObservationBlocks.Select(o => o.TargetId).ToHashSet();

        Assert.All(data.Targets, t => Assert.Contains(t.Id, targetsWithObs));
    }

    [Fact]
    public void Generate_Medium_DemandIsThreeToFiveTimesAvailableTime()
    {
        var data = GeneratedData.Get(SeedScale.Medium);
        long available = data.Nights.Sum(n =>
            (long)n.Interval.DurationMinutes * data.Telescopes.Count(t => t.SiteId == n.SiteId));
        long demand = data.ObservationBlocks.Where(o => o.State == ObservationBlockState.Pending).Sum(o => (long)o.DurationMinutes);

        Assert.InRange((double)demand / available, 3.0, 5.0);
    }

    [Fact]
    public void Generate_Medium_PendingObsPerSiteAreNearSpecM3Size()
    {
        // M3: a site plan in medium covers about 7,000 Pending OBs.
        var data = GeneratedData.Get(SeedScale.Medium);
        var sitesByTarget = data.VisibilityWindows
            .Join(data.Nights, w => w.NightId, n => n.Id, (w, n) => (w.TargetId, n.SiteId))
            .Distinct()
            .ToLookup(x => x.TargetId, x => x.SiteId);
        var pending = data.ObservationBlocks.Where(o => o.State == ObservationBlockState.Pending).ToList();

        foreach (var site in data.Sites)
        {
            var candidates = pending.Count(o => sitesByTarget[o.TargetId].Contains(site.Id));
            Assert.InRange(candidates, 5_000, 9_000);
        }
    }

    [Theory]
    [InlineData(SeedScale.Small)]
    [InlineData(SeedScale.Medium)]
    public void Generate_EveryObCanBeServedBySomeInstrument(SeedScale scale)
    {
        // M2 validation: at least one consortium instrument covers the OB's requirements.
        var data = GeneratedData.Get(scale);

        Assert.All(data.ObservationBlocks, o => Assert.Contains(data.Instruments, i => i.Satisfies(o.RequiredCapabilities)));
    }

    [Theory]
    [InlineData(SeedScale.Small)]
    [InlineData(SeedScale.Medium)]
    public void Generate_InstallationsRespectLatentPortsAndOneTelescopePerInstrumentAndDate(SeedScale scale)
    {
        var data = GeneratedData.Get(scale);

        foreach (var group in data.Installations.GroupBy(i => (i.NightId, i.TelescopeId)))
            Assert.True(group.Count() <= data.Latent.TelescopePorts[(int)group.Key.TelescopeId - 1]);
        Assert.Equal(data.Installations.Count, data.Installations.Select(i => (i.InstrumentId, i.NightDate)).Distinct().Count());
    }

    [Theory]
    [InlineData(SeedScale.Small)]
    [InlineData(SeedScale.Medium)]
    public void Generate_SomeWindowsExtendPastTheirNight(SeedScale scale)
    {
        // README → Assumptions 2: windows are input data and are stored as given.
        var data = GeneratedData.Get(scale);
        var nights = data.Nights.ToDictionary(n => n.Id);

        Assert.Contains(data.VisibilityWindows, w => !nights[w.NightId].Interval.Contains(w.Interval));
    }

    private static void AssertSequential(IEnumerable<long> ids) =>
        Assert.Equal(Enumerable.Range(1, ids.Count()).Select(i => (long)i), ids);
}
