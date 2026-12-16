using NightPlanner.Domain.Common;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Programs;

namespace NightPlanner.Domain.Tests;

internal static class TestData
{
    public static DateTime Utc(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    /// <summary>"22:00" on 2026-03-14, "01:30" on 2026-03-15 (hours &lt; 12 are after midnight).</summary>
    public static DateTime At(string hhmm)
    {
        var parts = hhmm.Split(':');
        var hour = int.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
        var minute = int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
        return hour < 12 ? Utc(2026, 3, 15, hour, minute) : Utc(2026, 3, 14, hour, minute);
    }

    public static TimeInterval Iv(string from, string to) => new(At(from), At(to));

    public static ScienceProgram NewProgram(int allocated = 600, long id = 1, ProgramCategory category = ProgramCategory.A) =>
        new("P-1", piUserId: 10, category, allocated, id);

    public static ObservationBlock NewOb(
        long programId = 1,
        int duration = 30,
        long? seriesId = null,
        long id = 100,
        TimeConstraint? timeConstraint = null) =>
        new(programId, targetId: 5, duration, ["imaging"], 50, 1.5, timeConstraint,
            Utc(2026, 3, 1, 12, 0), seriesId, id);
}
