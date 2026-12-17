using NightPlanner.Domain.Common;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Sites;
using NightPlanner.Infrastructure.Seeding;
using NightPlanner.Infrastructure.Seeding.Generation;

namespace NightPlanner.IntegrationTests.Seeding;

/// <summary>Every hard case of the manifest exists and has the property it claims — checked on the data itself.</summary>
public sealed class GeneratorHardCaseTests
{
    public static TheoryData<SeedScale, long> Datasets() => new()
    {
        { SeedScale.Small, 42 },
        { SeedScale.Small, 7 },
        { SeedScale.Small, 2027 },
        { SeedScale.Medium, 42 },
        { SeedScale.Medium, 7 },
    };

    [Theory]
    [MemberData(nameof(Datasets))]
    public void NightsAcrossUtcMidnight_ContainAUtcMidnight(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);
        var nights = data.Nights.ToDictionary(n => n.Id);

        Assert.NotEmpty(data.Manifest.NightsAcrossUtcMidnight);
        Assert.All(data.Manifest.NightsAcrossUtcMidnight, id =>
            Assert.True(nights[id].Interval.Contains(nights[id].Interval.End.Date)));
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void NightsStartingOnNextUtcDate_HaveNightDateBeforeStartDate(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);
        var nights = data.Nights.ToDictionary(n => n.Id);

        // Small has one site (Norte Ridge), whose nights start before UTC midnight: the case exists in medium only.
        if (scale == SeedScale.Medium)
            Assert.NotEmpty(data.Manifest.NightsStartingOnNextUtcDate);
        Assert.All(data.Manifest.NightsStartingOnNextUtcDate, id =>
            Assert.Equal(nights[id].NightDate.AddDays(1), DateOnly.FromDateTime(nights[id].Interval.Start)));
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void ClosureEpisodes_AreClosedOnlyInsideTheEpisode(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);

        Assert.Equal(data.Sites.Count, data.Manifest.ClosureEpisodes.Count);
        foreach (var episode in data.Manifest.ClosureEpisodes)
        {
            var nightHours = ForecastsOfNight(data, episode.NightId);
            Assert.InRange(episode.Interval.DurationMinutes, 120, 240);
            Assert.All(nightHours, f => Assert.Equal(episode.Interval.Contains(f.HourStart), f.IsSiteClosed));
        }
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void NightsClosedAllNight_AreClosedInEveryForecastHour(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);

        Assert.Equal(data.Sites.Count, data.Manifest.NightsClosedAllNight.Count);
        foreach (var nightId in data.Manifest.NightsClosedAllNight)
        {
            var night = data.Nights.Single(n => n.Id == nightId);
            var hours = ForecastsOfNight(data, nightId);
            Assert.Equal(DataGenerator.NightHours(night).Count, hours.Count);
            Assert.All(hours, f => Assert.True(f.IsSiteClosed));
        }
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void Forecast_CoversEveryMinuteOfEveryNight_ExceptDeliberateGaps(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);
        var rows = data.Forecasts.Select(f => (f.SiteId, f.HourStart)).ToHashSet();
        var gaps = data.Manifest.ForecastGaps;

        Assert.NotEmpty(data.Manifest.NightsWithoutForecast);
        Assert.Contains(gaps, g => !data.Manifest.NightsWithoutForecast.Contains(g.NightId)); // a partial gap too
        foreach (var night in data.Nights)
        {
            // Walk the night minute by minute: each minute must lie in a forecast hour, unless a gap covers it.
            for (var minute = night.Interval.Start; minute < night.Interval.End; minute = minute.AddMinutes(1))
            {
                var hour = new DateTime(minute.Ticks - (minute.Ticks % TimeSpan.TicksPerHour), DateTimeKind.Utc);
                var inGap = gaps.Any(g => g.NightId == night.Id && g.Interval.Contains(minute));
                Assert.True(rows.Contains((night.SiteId, hour)) != inGap,
                    $"Night {night.Id} minute {minute:O}: forecast={rows.Contains((night.SiteId, hour))}, gap={inGap}");
            }
        }
    }

    [Fact]
    public void Forecast_PartialFirstAndLastHoursAreIncluded()
    {
        // Spec fix: night 18:37–05:12 → hours 18:00 … 05:00.
        var night = new Night(1, new DateOnly(2027, 1, 4), new TimeInterval(
            new DateTime(2027, 1, 4, 18, 37, 0, DateTimeKind.Utc), new DateTime(2027, 1, 5, 5, 12, 0, DateTimeKind.Utc)));

        var hours = DataGenerator.NightHours(night);

        Assert.Equal(new DateTime(2027, 1, 4, 18, 0, 0, DateTimeKind.Utc), hours[0]);
        Assert.Equal(new DateTime(2027, 1, 5, 5, 0, 0, DateTimeKind.Utc), hours[^1]);
        Assert.Equal(12, hours.Count);
    }

    [Fact]
    public void Forecast_NightEndingOnTheHour_DoesNotIncludeThatHour()
    {
        var night = new Night(1, new DateOnly(2027, 1, 4), new TimeInterval(
            new DateTime(2027, 1, 4, 19, 0, 0, DateTimeKind.Utc), new DateTime(2027, 1, 5, 5, 0, 0, DateTimeKind.Utc)));

        var hours = DataGenerator.NightHours(night);

        Assert.Equal((10, new DateTime(2027, 1, 5, 4, 0, 0, DateTimeKind.Utc)), (hours.Count, hours[^1]));
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void Dependencies_HaveTheManifestShapesAndNoCycle(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);
        var edges = data.Dependencies.ToDictionary(d => (d.PredecessorId, d.SuccessorId));
        var obs = data.ObservationBlocks.ToDictionary(o => o.Id);
        var m = data.Manifest;

        Assert.Equal(scale == SeedScale.Small ? 5 : 30, m.LongChain.Count);
        Assert.NotEmpty(m.Chains);
        foreach (var chain in m.Chains.Append(m.LongChain))
        {
            for (var i = 1; i < chain.Count; i++)
                Assert.True(edges.ContainsKey((chain[i - 1], chain[i])));
        }
        Assert.NotEmpty(m.Diamonds);
        foreach (var d in m.Diamonds)
        {
            Assert.True(edges.ContainsKey((d[0], d[1])) && edges.ContainsKey((d[0], d[2])));
            Assert.True(edges.ContainsKey((d[1], d[3])) && edges.ContainsKey((d[2], d[3])));
        }
        Assert.NotEmpty(m.CrossNightLagEdges);
        Assert.All(m.CrossNightLagEdges, e => Assert.True(edges[(e.PredecessorId, e.SuccessorId)].LagMinutes > 12 * 60));
        Assert.NotEmpty(m.CompletedPredecessorEdges);
        Assert.All(m.CompletedPredecessorEdges, e =>
        {
            Assert.Equal(ObservationBlockState.Completed, obs[e.PredecessorId].State);
            Assert.Equal(ObservationBlockState.Pending, obs[e.SuccessorId].State);
        });
        Assert.All(data.Dependencies, d => Assert.Equal(obs[d.PredecessorId].ProgramId, obs[d.SuccessorId].ProgramId));
        AssertAcyclic(data.Dependencies);
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void UnplaceableObs_AreUnplaceableForTheirStatedReason(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);
        var obs = data.ObservationBlocks.ToDictionary(o => o.Id);
        var cases = data.Manifest.UnplaceableObs;

        Assert.Equal(Enum.GetValues<UnplaceableKind>().Order(), cases.Select(c => c.Kind).Order());
        foreach (var c in cases)
        {
            var ob = obs[c.ObId];
            Assert.Equal(ObservationBlockState.Pending, ob.State);
            var windows = data.VisibilityWindows.Where(w => w.TargetId == ob.TargetId).ToList();
            var siteIds = windows.Select(w => data.Nights.Single(n => n.Id == w.NightId).SiteId).Distinct().ToList();
            var forecasts = data.Forecasts.Where(f => siteIds.Contains(f.SiteId)).ToList();
            switch (c.Kind)
            {
                case UnplaceableKind.NeverVisible:
                    Assert.Empty(windows);
                    break;
                case UnplaceableKind.LongerThanAnyWindow:
                    Assert.NotEmpty(windows);
                    Assert.All(windows, w => Assert.True(w.Interval.DurationMinutes < ob.DurationMinutes));
                    break;
                case UnplaceableKind.CloudLimitBelowEveryForecast:
                    Assert.NotEmpty(forecasts);
                    Assert.All(forecasts, f => Assert.True(f.CloudCoverPercent > ob.MaxCloudCoverPercent));
                    break;
                case UnplaceableKind.SeeingLimitBelowEveryForecast:
                    Assert.NotEmpty(forecasts);
                    Assert.All(forecasts, f => Assert.True(f.SeeingArcsec > ob.MaxSeeingArcsec));
                    break;
                case UnplaceableKind.StartRangeOutsideEveryNight:
                    var range = ob.TimeConstraint!.Value;
                    Assert.All(data.Nights.Where(n => siteIds.Contains(n.SiteId)), n =>
                        Assert.False(n.Interval.Start <= range.LatestStart && range.EarliestStart < n.Interval.End));
                    break;
                case UnplaceableKind.NoInstalledInstrument:
                    var serving = data.Instruments.Where(i => i.Satisfies(ob.RequiredCapabilities)).Select(i => i.Id).ToList();
                    Assert.NotEmpty(serving); // valid for M2 …
                    Assert.DoesNotContain(data.Installations, i => serving.Contains(i.InstrumentId)); // … but never installed
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(c.Kind), c.Kind, null);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void QuotaCases_HaveTheStatedRemainingMinutes(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);
        var programs = data.Programs.ToDictionary(p => p.Id);

        Assert.Equal(Enum.GetValues<QuotaCaseKind>().Order(), data.Manifest.QuotaCases.Select(c => c.Kind).Order());
        foreach (var c in data.Manifest.QuotaCases)
        {
            var program = programs[c.ProgramId];
            Assert.Equal(c.RemainingMinutes, program.AvailableMinutes);
            Assert.True(program.UsedMinutes > 0);
            switch (c.Kind)
            {
                case QuotaCaseKind.Exhausted:
                    Assert.Equal(0, c.RemainingMinutes);
                    break;
                case QuotaCaseKind.BelowShortestOb:
                    Assert.InRange(c.RemainingMinutes, 1, ObservationBlock.MinDurationMinutes - 1);
                    break;
                case QuotaCaseKind.ExactlyOneOb:
                    var ob = data.ObservationBlocks.Single(o => o.Id == c.ObId);
                    Assert.Equal((c.ProgramId, c.RemainingMinutes, ObservationBlockState.Pending), (ob.ProgramId, ob.DurationMinutes, ob.State));
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(c.Kind), c.Kind, null);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void DurationEqualsWindow_FitsExactlyInsideACleanNight(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);
        var fit = data.Manifest.DurationEqualsWindow;
        var ob = data.ObservationBlocks.Single(o => o.Id == fit.ObId);
        var window = data.VisibilityWindows.Single(w => w.Id == fit.VisibilityWindowId);
        var night = data.Nights.Single(n => n.Id == fit.NightId);

        Assert.Equal((ob.TargetId, night.Id), (window.TargetId, window.NightId));
        Assert.Equal(window.Interval.DurationMinutes, ob.DurationMinutes);
        Assert.True(night.Interval.Contains(window.Interval));
        // Weather and instruments do not get in the way: every hour of the window is forecast and open.
        var hours = ForecastsOfNight(data, night.Id).Where(f => f.Interval.Overlaps(window.Interval)).ToList();
        var firstHour = FloorToHour(window.Interval.Start);
        var lastHour = FloorToHour(window.Interval.End.AddMinutes(-1));
        Assert.Equal((int)((lastHour - firstHour).TotalHours) + 1, hours.Count);
        Assert.All(hours, f => Assert.False(f.IsSiteClosed));
        Assert.Contains(data.Installations, i => i.NightId == night.Id
            && data.Instruments.Single(x => x.Id == i.InstrumentId).Satisfies(ob.RequiredCapabilities));
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void TimeCriticalObs_HaveStartRanges_IncludingZeroWidth(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);
        var obs = data.ObservationBlocks.ToDictionary(o => o.Id);
        var m = data.Manifest;

        Assert.NotEmpty(m.ZeroWidthTimeCriticalObs);
        Assert.Contains(m.TimeCriticalObs, id => !m.ZeroWidthTimeCriticalObs.Contains(id));
        Assert.All(m.TimeCriticalObs, id => Assert.True(obs[id].IsTimeCritical));
        Assert.All(m.ZeroWidthTimeCriticalObs, id =>
            Assert.Equal(obs[id].TimeConstraint!.Value.EarliestStart, obs[id].TimeConstraint!.Value.LatestStart));
        Assert.Equal(m.TimeCriticalObs.Order(), data.ObservationBlocks.Where(o => o.IsTimeCritical).Select(o => o.Id)
            .Except(m.UnplaceableObs.Where(u => u.Kind == UnplaceableKind.StartRangeOutsideEveryNight).Select(u => u.ObId)).Order());
    }

    [Theory]
    [MemberData(nameof(Datasets))]
    public void NeverInstalledInstruments_ExistButAreNeverInstalled(SeedScale scale, long seed)
    {
        var data = GeneratedData.Get(scale, seed);

        Assert.NotEmpty(data.Manifest.NeverInstalledInstruments);
        Assert.DoesNotContain(data.Installations, i => data.Manifest.NeverInstalledInstruments.Contains(i.InstrumentId));
    }

    private static DateTime FloorToHour(DateTime value) =>
        new(value.Ticks - (value.Ticks % TimeSpan.TicksPerHour), DateTimeKind.Utc);

    private static List<NightPlanner.Domain.Weather.ForecastInterval> ForecastsOfNight(SeedData data, long nightId)
    {
        var night = data.Nights.Single(n => n.Id == nightId);
        var hours = DataGenerator.NightHours(night).ToHashSet();
        return data.Forecasts.Where(f => f.SiteId == night.SiteId && hours.Contains(f.HourStart)).ToList();
    }

    private static void AssertAcyclic(IReadOnlyList<Dependency> dependencies)
    {
        // Kahn's algorithm: every node must be removed.
        var indegree = new Dictionary<long, int>();
        var successors = new Dictionary<long, List<long>>();
        foreach (var d in dependencies)
        {
            indegree.TryAdd(d.PredecessorId, 0);
            indegree[d.SuccessorId] = indegree.GetValueOrDefault(d.SuccessorId) + 1;
            (successors.TryGetValue(d.PredecessorId, out var list) ? list : successors[d.PredecessorId] = []).Add(d.SuccessorId);
        }
        var queue = new Queue<long>(indegree.Where(kv => kv.Value == 0).Select(kv => kv.Key));
        var removed = 0;
        while (queue.TryDequeue(out var node))
        {
            removed++;
            foreach (var next in successors.GetValueOrDefault(node, []))
            {
                if (--indegree[next] == 0)
                    queue.Enqueue(next);
            }
        }
        Assert.Equal(indegree.Count, removed);
    }
}
