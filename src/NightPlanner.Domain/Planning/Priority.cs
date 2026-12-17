using NightPlanner.Domain.Common;
using NightPlanner.Domain.Programs;

namespace NightPlanner.Domain.Planning;

/// <summary>
/// Spec §2.2. Score(OB) = W(category) + min(2 × WaitingNights, 30) + (time-critical ? 50 : 0);
/// Value(OB) = Score × Duration / 60. Value is kept exact as the integer <c>WeightedMinutes = Score × Duration</c>
/// (strategies compare and sum it); divide by 60 only for output.
/// </summary>
public static class Priority
{
    public const int MaxWaitingBonus = 30;
    public const int TimeCriticalBonus = 50;

    public static int CategoryWeight(ProgramCategory category) => category switch
    {
        ProgramCategory.A => 100,
        ProgramCategory.B => 60,
        ProgramCategory.C => 30,
        _ => throw new DomainException($"Unknown program category {category}."),
    };

    /// <summary>Whole days from the UTC submission date to the night date, never negative.</summary>
    public static int WaitingNights(DateTime submittedAt, DateOnly nightDate) =>
        Math.Max(0, nightDate.DayNumber - DateOnly.FromDateTime(submittedAt).DayNumber);

    public static int Score(ProgramCategory category, int waitingNights, bool isTimeCritical) =>
        CategoryWeight(category)
        + (int)Math.Min(2L * Math.Max(0, waitingNights), MaxWaitingBonus) // long: 2 × int.MaxValue must not wrap
        + (isTimeCritical ? TimeCriticalBonus : 0);

    public static long WeightedMinutes(int score, int durationMinutes) => (long)score * durationMinutes;

    /// <summary>Value in "weighted hours" for display/API.</summary>
    public static double ToValue(long weightedMinutes) => weightedMinutes / 60.0;
}
