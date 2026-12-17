using NightPlanner.Domain.Common;
using NightPlanner.Domain.Programs;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Targets;

namespace NightPlanner.Infrastructure.Seeding.Generation;

internal sealed partial class DataGenerator
{
    private const int QuotaCaseUsedMinutes = 600;
    private const int ExactQuotaObDuration = 45;
    private const int BelowShortestRemaining = 3;
    private const int AltitudeLimitDelta = 60_000;      // |φ − δ| in milli-degrees above which a target never reaches 30°
    private const int HalfWidthPerMilliDegree = 46;     // ≈ 4.6 min of hour angle per degree below that limit
    private const int SiderealDayMinutes = 1436;
    private const int WindowMarginMinutes = 60;         // windows may extend past the night (README → Assumptions)
    private const int MinWindowMinutes = 10;

    private sealed record QuotaPlan(int ExhaustedIndex, int BelowIndex, int ExactIndex);

    private QuotaPlan GeneratePrograms()
    {
        var categories = new List<ProgramCategory>();
        if (_parameters.Scale == SeedScale.Small)
        {
            categories.AddRange([ProgramCategory.A, ProgramCategory.B, ProgramCategory.B, ProgramCategory.C, ProgramCategory.C]);
        }
        else
        {
            var a = _profile.Programs / 5;
            var b = (_profile.Programs - a) / 2;
            for (var i = 0; i < _profile.Programs; i++)
                categories.Add(i < a ? ProgramCategory.A : i < a + b ? ProgramCategory.B : ProgramCategory.C);
            Rng("programs").Shuffle(categories);
        }

        // Quota cases: the last two C programs are exhausted / below the shortest OB, the last B fits exactly one OB.
        var cIndexes = Enumerable.Range(0, categories.Count).Where(i => categories[i] == ProgramCategory.C).ToList();
        var bIndexes = Enumerable.Range(0, categories.Count).Where(i => categories[i] == ProgramCategory.B).ToList();
        var plan = new QuotaPlan(ExhaustedIndex: cIndexes[^2], BelowIndex: cIndexes[^1], ExactIndex: bIndexes[^1]);

        // Total allocation ≈ 1.1 × available telescope time, split by category weight (A 3, B 2, C 1) ± 20 %.
        long available = 0;
        for (var s = 0; s < _sites.Count; s++)
        {
            foreach (var night in _nightsBySite[s])
                available += (long)night.Interval.DurationMinutes * _sites[s].Telescopes.Count;
        }
        var budget = available * 11 / 10;
        var weights = new long[categories.Count];
        for (var i = 0; i < categories.Count; i++)
        {
            var categoryWeight = categories[i] switch { ProgramCategory.A => 3, ProgramCategory.B => 2, _ => 1 };
            weights[i] = categoryWeight * Rng("programs", i + 1).Next(80, 121);
        }
        var weightSum = weights.Sum();

        for (var i = 0; i < categories.Count; i++)
        {
            int allocated;
            if (i == plan.ExhaustedIndex)
                allocated = QuotaCaseUsedMinutes;
            else if (i == plan.BelowIndex)
                allocated = QuotaCaseUsedMinutes + BelowShortestRemaining;
            else if (i == plan.ExactIndex)
                allocated = QuotaCaseUsedMinutes + ExactQuotaObDuration;
            else
                allocated = (int)(budget * weights[i] / weightSum / 5 * 5);

            var pi = _parameters.Scale == SeedScale.Small ? (i < 3 ? 1 : 2) : (i % _profile.PrincipalInvestigators) + 1;
            var code = $"{categories[i]}{i + 1:000}";
            _programs.Add(new ScienceProgram(code, pi, categories[i], allocated, id: i + 1));
        }
        return plan;
    }

    private const int HardCaseTargets = 4;

    private TargetSpec _neverVisibleTarget = null!;
    private TargetSpec _shortWindowsTarget = null!;
    private TargetSpec _cleanWindowTarget = null!;
    private TargetSpec _exactWindowTarget = null!;

    private void GenerateTargets()
    {
        var normal = _profile.Targets - HardCaseTargets;
        var totalTelescopes = _telescopes.Count;
        long totalAllocated = _programs.Sum(p => (long)p.AllocatedMinutes);

        for (var i = 0; i < normal; i++)
        {
            var id = i + 1;
            var rng = Rng("targets", id);
            var owner = i < _programs.Count ? _programs[i] : PickWeightedProgram(rng.Next(0, (int)totalAllocated));
            var home = SiteForTelescopeSlot(rng.Next(0, totalTelescopes));
            var second = _sites.Count > 1 && rng.Chance(_profile.TwoSiteTargetPercent)
                ? (home + 1 + rng.Next(0, _sites.Count - 1)) % _sites.Count
                : -1;
            var dec = Math.Clamp((_sites[home].LatitudeDeg * 1000) + rng.Next(-45_000, 45_001), -89_000, 89_000);
            var ra = rng.Next(0, 360_000);
            int[] siteIndexes = second < 0 ? [home] : [Math.Min(home, second), Math.Max(home, second)];
            _targets.Add(new TargetSpec(new Target($"TGT-{id:00000}", id), owner, siteIndexes, ra, dec));
        }

        // Hard-case targets: constructed, never picked from random data, so every seed has them. All at site 0,
        // owned by program 1. Transit at solar midnight of the clean night puts the windows well inside it.
        var site0 = _sites[0];
        var owner0 = _programs[0];
        var cleanDate = CleanNightAt(0).NightDate;
        var raForMidnightTransit = (int)(((LocalSiderealSeconds(cleanDate) * 100) + 23) / 24);
        var lat0 = site0.LatitudeDeg * 1000;
        _neverVisibleTarget = AddHardTarget("HC-NEVER-VISIBLE", owner0, ra: 0, dec: -89_000);          // |φ − δ| ≥ 60° at every site
        _shortWindowsTarget = AddHardTarget("HC-SHORT-WINDOWS", owner0, ra: 180_000, dec: lat0 + 50_000); // windows ≤ 92 min
        _cleanWindowTarget = AddHardTarget("HC-CLEAN-WINDOW", owner0, raForMidnightTransit, lat0 + 40_000); // 184-min windows
        _exactWindowTarget = AddHardTarget("HC-EXACT-WINDOW", owner0, raForMidnightTransit, lat0 + 55_000); // 46-min windows
    }

    private TargetSpec AddHardTarget(string name, ScienceProgram owner, int ra, int dec)
    {
        var id = _targets.Count + 1;
        var spec = new TargetSpec(new Target(name, id), owner, [0], ra, dec);
        _targets.Add(spec);
        return spec;
    }

    private ScienceProgram PickWeightedProgram(int ticket)
    {
        foreach (var program in _programs)
        {
            ticket -= program.AllocatedMinutes;
            if (ticket < 0)
                return program;
        }
        return _programs[^1];
    }

    private int SiteForTelescopeSlot(int slot)
    {
        for (var s = 0; s < _sites.Count; s++)
        {
            slot -= _sites[s].Telescopes.Count;
            if (slot < 0)
                return s;
        }
        return _sites.Count - 1;
    }

    /// <summary>
    /// Simplified visibility (generator only; the spec treats windows as input): a target is above 30° for
    /// ±H around transit, H shrinking linearly with |φ − δ|; transit drifts with local sidereal time (236 s/day).
    /// Windows are clipped to the night ± 60 min, so some extend past the night on purpose.
    /// </summary>
    private void GenerateVisibilityWindows()
    {
        foreach (var target in _targets)
        {
            foreach (var s in target.SiteIndexes)
            {
                var site = _sites[s];
                var delta = Math.Abs((site.LatitudeDeg * 1000) - target.DecMilliDeg);
                if (delta >= AltitudeLimitDelta)
                    continue;
                var halfWidth = (AltitudeLimitDelta - delta) * HalfWidthPerMilliDegree / 10_000;
                if (halfWidth <= 0)
                    continue;

                var raSeconds = (long)target.RaMilliDeg * 24 / 100;
                foreach (var night in _nightsBySite[s])
                {
                    var offset = (((raSeconds - LocalSiderealSeconds(night.NightDate)) % 86_400) + 86_400) % 86_400;
                    if (offset >= 43_200)
                        offset -= 86_400;
                    var solarMidnight = Utc(night.NightDate.AddDays(1)).AddMinutes(SolarMidnightMinutes(site.LongitudeDeg));
                    var transit = solarMidnight.AddMinutes(FloorDiv(offset, 60));
                    var lowerBound = night.Interval.Start.AddMinutes(-WindowMarginMinutes);
                    var upperBound = night.Interval.End.AddMinutes(WindowMarginMinutes);

                    for (var j = -1; j <= 1; j++)
                    {
                        var centre = transit.AddMinutes(j * SiderealDayMinutes);
                        var from = Max(centre.AddMinutes(-halfWidth), lowerBound);
                        var to = Min(centre.AddMinutes(halfWidth), upperBound);
                        if ((to - from).TotalMinutes < MinWindowMinutes)
                            continue;
                        var window = new VisibilityWindow(target.Target.Id, night.Id, new TimeInterval(from, to), id: _windows.Count + 1);
                        _windows.Add(window);
                        target.Windows.Add(window);
                    }
                }
            }
        }
    }

    /// <summary>Local sidereal time at solar midnight, in seconds, advancing 236 s per day (integer model).</summary>
    internal static long LocalSiderealSeconds(DateOnly date) => (24_000 + (236L * date.DayNumber)) % 86_400;

    private static long FloorDiv(long a, long b) => (a / b) - ((a % b != 0) && ((a < 0) ^ (b < 0)) ? 1 : 0);

    private static DateTime Max(DateTime a, DateTime b) => a > b ? a : b;

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    private Night CleanNightAt(int siteIndex) => _nightsBySite[siteIndex][HardCaseNight(siteIndex, CleanNight)];
}
