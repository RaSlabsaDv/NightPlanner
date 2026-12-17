using NightPlanner.Domain.Common;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Programs;
using NightPlanner.Domain.Targets;
using NightPlanner.Scheduling;

namespace NightPlanner.Infrastructure.Seeding.Generation;

internal sealed partial class DataGenerator
{
    private const int HardCaseObs = 10;
    private const int QuotaHistoryObsPerProgram = 2;
    private const int TimeCriticalPercent = 5;
    private const int ZeroWidthPercent = 10;
    private const int GeneralHistoryMaxUsedPercent = 30;

    private static readonly int[] CloudLimits = [20, 30, 50, 70, 90, 100];
    private static readonly double[] SeeingLimits = [0.8, 1.0, 1.5, 2.0, 3.0];

    private sealed record ObservationResult(
        List<UnplaceableOb> Unplaceable,
        List<QuotaCase> QuotaCases,
        WindowFit DurationEqualsWindow,
        List<long> TimeCritical,
        List<long> ZeroWidthTimeCritical,
        List<ObservationBlock> NormalPending,
        List<ObservationBlock> GeneralHistory);

    /// <summary>
    /// Id order: normal Pending OBs, then Completed history OBs (quota cases first), then hard-case OBs. New kinds of
    /// OBs on later days are appended after these, so existing ids never move.
    /// </summary>
    private ObservationResult GenerateObservationBlocks(QuotaPlan plan)
    {
        var normalTargets = _targets.Take(_targets.Count - HardCaseTargets).ToList();
        var quotaPrograms = new[] { plan.ExhaustedIndex, plan.BelowIndex, plan.ExactIndex };
        var normalCount = _profile.ObservationBlocks - HardCaseObs
            - (quotaPrograms.Length * QuotaHistoryObsPerProgram) - _profile.GeneralHistoryObs;

        var timeCritical = new List<long>();
        var zeroWidth = new List<long>();
        var normalPending = new List<ObservationBlock>();
        for (var i = 0; i < normalCount; i++)
        {
            var ob = NormalOb(i, normalTargets, timeCritical, zeroWidth);
            normalPending.Add(ob);
        }

        var targetsByProgram = _programs.Select(p => normalTargets.Where(t => t.Owner.Id == p.Id).ToList()).ToList();

        // Quota cases: Used = 600 through real Complete transitions, leaving Remaining = 0, 3 and 45 minutes.
        foreach (var index in quotaPrograms)
        {
            for (var k = 0; k < QuotaHistoryObsPerProgram; k++)
                AddHistoryOb(_programs[index], targetsByProgram[index][0], QuotaCaseUsedMinutes / QuotaHistoryObsPerProgram, Rng("history.quota", (index * 10) + k));
        }

        var generalHistory = new List<ObservationBlock>();
        for (var k = 0; k < _profile.GeneralHistoryObs; k++)
        {
            var rng = Rng("history", k);
            var duration = rng.Next(5, 61);
            var start = rng.Next(0, _programs.Count);
            ScienceProgram? program = null;
            for (var step = 0; step < _programs.Count && program is null; step++)
            {
                var candidate = (start + step) % _programs.Count;
                var p = _programs[candidate];
                if (!quotaPrograms.Contains(candidate)
                    && (long)(p.UsedMinutes + duration) * 100 <= (long)p.AllocatedMinutes * GeneralHistoryMaxUsedPercent)
                    program = p;
            }
            if (program is null)
                throw new InvalidOperationException("No program can take another history OB; the scale profile is inconsistent.");
            generalHistory.Add(AddHistoryOb(program, targetsByProgram[(int)program.Id - 1][0], duration, rng));
        }

        // Hard cases.
        var unplaceable = new List<UnplaceableOb>();
        var hardSubmitted = Utc(_parameters.SemesterStart).AddDays(-30);
        var weatherTarget = _cleanWindowTarget;
        var weatherNight = CleanNightAt(0);

        unplaceable.Add(new(HardOb(_neverVisibleTarget, 60, ["imaging"], 100, 3.0, null, hardSubmitted).Id, UnplaceableKind.NeverVisible, UnscheduledReason.NotVisible));
        unplaceable.Add(new(HardOb(_shortWindowsTarget, 480, ["imaging"], 100, 3.0, null, hardSubmitted).Id, UnplaceableKind.LongerThanAnyWindow, UnscheduledReason.NotVisible));
        unplaceable.Add(new(HardOb(weatherTarget, 30, ["imaging"], 0, 3.0, null, hardSubmitted).Id, UnplaceableKind.CloudLimitBelowEveryForecast, UnscheduledReason.Weather));
        unplaceable.Add(new(HardOb(weatherTarget, 30, ["imaging"], 100, 0.3, null, hardSubmitted).Id, UnplaceableKind.SeeingLimitBelowEveryForecast, UnscheduledReason.Weather));
        var outsideStart = weatherNight.Interval.End.AddMinutes(60);
        var outside = HardOb(weatherTarget, 30, ["imaging"], 100, 3.0, new TimeConstraint(outsideStart, outsideStart.AddMinutes(60)), hardSubmitted);
        unplaceable.Add(new(outside.Id, UnplaceableKind.StartRangeOutsideEveryNight, UnscheduledReason.TimeConstraint));
        unplaceable.Add(new(HardOb(_cleanWindowTarget, 30, ["polarimetry"], 100, 3.0, null, hardSubmitted).Id, UnplaceableKind.NoInstalledInstrument, null));

        var exactNight = CleanNightAt(0);
        var exactWindow = _exactWindowTarget.Windows.Single(w => w.NightId == exactNight.Id);
        var exactWindowOb = HardOb(_exactWindowTarget, exactWindow.Interval.DurationMinutes, ["imaging"], 100, 3.0, null, hardSubmitted);

        var exactProgram = _programs[plan.ExactIndex];
        var exactQuotaOb = HardOb(targetsByProgram[plan.ExactIndex][0], ExactQuotaObDuration, ["imaging"], 100, 3.0, null, hardSubmitted);

        // Time-critical OBs placed on purpose (the 5 % among normal OBs is random): one with a zero-width start
        // range at the start of a clean window, one with a 60-minute range inside it.
        var tcWindow = weatherTarget.Windows.Single(w => w.NightId == weatherNight.Id);
        var tcStart = tcWindow.Interval.Start;
        var zeroWidthOb = HardOb(weatherTarget, 30, ["imaging"], 100, 3.0, new TimeConstraint(tcStart, tcStart), hardSubmitted);
        var rangedOb = HardOb(weatherTarget, 30, ["imaging"], 100, 3.0,
            new TimeConstraint(tcStart, tcStart.AddMinutes(Math.Min(60, tcWindow.Interval.DurationMinutes - 30))), hardSubmitted);
        timeCritical.Add(zeroWidthOb.Id);
        timeCritical.Add(rangedOb.Id);
        zeroWidth.Add(zeroWidthOb.Id);

        return new ObservationResult(
            unplaceable,
            [
                new(_programs[plan.ExhaustedIndex].Id, QuotaCaseKind.Exhausted, _programs[plan.ExhaustedIndex].AvailableMinutes, null),
                new(_programs[plan.BelowIndex].Id, QuotaCaseKind.BelowShortestOb, _programs[plan.BelowIndex].AvailableMinutes, null),
                new(exactProgram.Id, QuotaCaseKind.ExactlyOneOb, exactProgram.AvailableMinutes, exactQuotaOb.Id),
            ],
            new WindowFit(exactWindowOb.Id, exactWindow.Id, exactNight.Id),
            timeCritical,
            zeroWidth,
            normalPending,
            generalHistory);
    }

    private ObservationBlock NormalOb(int index, List<TargetSpec> normalTargets, List<long> timeCritical, List<long> zeroWidth)
    {
        var id = _obs.Count + 1;
        var rng = Rng("obs", id);
        var pick = rng.Next(0, normalTargets.Count);
        var target = index < normalTargets.Count ? normalTargets[index] : normalTargets[pick];
        var duration = DrawDuration(rng);
        var requirements = DrawRequirements(rng, target.SiteIndexes[0]);
        var cloud = rng.Pick(CloudLimits);
        var seeing = rng.Pick(SeeingLimits);
        var submitted = DrawSubmitted(rng);

        TimeConstraint? constraint = null;
        var isTimeCritical = rng.Chance(TimeCriticalPercent);
        var isZeroWidth = rng.Chance(ZeroWidthPercent);
        var width = rng.Next(1, 121);
        var slot = rng.Next(0, 1_000_000);
        if (isTimeCritical)
        {
            var fitting = target.Windows.Where(w => w.Interval.DurationMinutes >= duration).ToList();
            if (fitting.Count > 0)
            {
                var window = fitting[slot % fitting.Count];
                var span = window.Interval.DurationMinutes - duration;
                var earliest = window.Interval.Start.AddMinutes(slot % (span + 1));
                constraint = new TimeConstraint(earliest, earliest.AddMinutes(isZeroWidth ? 0 : width));
            }
        }

        var ob = new ObservationBlock(target.Owner.Id, target.Target.Id, duration, requirements, cloud, seeing, constraint, submitted, id: id);
        _obs.Add(ob);
        if (constraint is not null)
        {
            timeCritical.Add(id);
            if (isZeroWidth)
                zeroWidth.Add(id);
        }
        return ob;
    }

    private ObservationBlock AddHistoryOb(ScienceProgram program, TargetSpec target, int duration, SeedRandom rng)
    {
        var start = Utc(_parameters.SemesterStart);
        var submitted = start.AddDays(-rng.Next(90, 151));
        var completed = start.AddDays(-rng.Next(1, 61)).AddMinutes(rng.Next(0, 1440));
        var ob = new ObservationBlock(program.Id, target.Target.Id, duration, ["imaging"], 100, 3.0, null, submitted, id: _obs.Count + 1);
        ob.Schedule(program);
        ob.Start();
        ob.Complete(program, completed);
        _obs.Add(ob);
        return ob;
    }

    private ObservationBlock HardOb(
        TargetSpec target, int duration, string[] requirements, double cloud, double seeing, TimeConstraint? constraint, DateTime submitted)
    {
        var ob = new ObservationBlock(target.Owner.Id, target.Target.Id, duration, requirements, cloud, seeing, constraint, submitted, id: _obs.Count + 1);
        _obs.Add(ob);
        return ob;
    }


    /// <summary>30 % 5–30 min, 40 % 30–90, 25 % 90–240, 5 % 240–480 (mean ≈ 88 min).</summary>
    private static int DrawDuration(SeedRandom rng)
    {
        var bucket = rng.Next(0, 100);
        return bucket switch
        {
            < 30 => rng.Next(5, 31),
            < 70 => rng.Next(30, 91),
            < 95 => rng.Next(90, 241),
            _ => rng.Next(240, 481),
        };
    }

    /// <summary>A subset of the capabilities of one installable instrument at the site, so some instrument can serve it.</summary>
    private string[] DrawRequirements(SeedRandom rng, int siteIndex)
    {
        var candidates = _instruments.Where(i => i.SiteIndex == siteIndex && !i.NeverInstalled).ToList();
        var instrument = candidates[rng.Next(0, candidates.Count)];
        var capabilities = instrument.Instrument.Capabilities;
        var addFirst = rng.Chance(50);
        var addSecond = rng.Chance(30);
        var choice = rng.Next(0, 1_000);
        if (instrument.Kind == InstrumentKind.Imager)
        {
            var filters = capabilities.Where(c => c.StartsWith("filter:", StringComparison.Ordinal)).ToList();
            return addFirst ? ["imaging", filters[choice % filters.Count]] : ["imaging"];
        }

        var slits = capabilities.Where(c => c.StartsWith("slit:", StringComparison.Ordinal)).ToList();
        var resolution = capabilities.First(c => c.StartsWith("resolution:", StringComparison.Ordinal));
        var requirements = new List<string> { "spectroscopy" };
        if (addFirst)
            requirements.Add(slits[choice % slits.Count]);
        if (addSecond)
            requirements.Add(resolution);
        return [.. requirements];
    }

    /// <summary>90 % within 60 days before the semester, 10 % during its first third.</summary>
    private DateTime DrawSubmitted(SeedRandom rng)
    {
        var start = Utc(_parameters.SemesterStart);
        var before = rng.Chance(90);
        var minutesBefore = rng.Next(0, 60 * 1440);
        var minutesAfter = rng.Next(0, Math.Max(1, _profile.Nights * 1440 / 3));
        return before ? start.AddMinutes(-minutesBefore) : start.AddMinutes(minutesAfter);
    }
}
