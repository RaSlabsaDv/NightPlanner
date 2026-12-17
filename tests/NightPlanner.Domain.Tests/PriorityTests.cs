using NightPlanner.Domain.Planning;
using NightPlanner.Domain.Programs;
using static NightPlanner.Domain.Tests.TestData;

namespace NightPlanner.Domain.Tests;

public sealed class PriorityTests
{
    [Theory]
    [InlineData(ProgramCategory.A, 100)]
    [InlineData(ProgramCategory.B, 60)]
    [InlineData(ProgramCategory.C, 30)]
    public void Score_CategoryWeight_NoBonuses(ProgramCategory category, int expected) =>
        Assert.Equal(expected, Priority.Score(category, waitingNights: 0, isTimeCritical: false));

    [Theory]
    [InlineData(1, 62)]
    [InlineData(14, 88)]
    [InlineData(15, 90)] // cap reached exactly
    [InlineData(40, 90)] // capped at 30
    [InlineData(-3, 60)] // negative clamps to 0
    public void Score_WaitingBonus_IsTwicePerNightCappedAt30(int waitingNights, int expected) =>
        Assert.Equal(expected, Priority.Score(ProgramCategory.B, waitingNights, isTimeCritical: false));

    [Fact]
    public void Score_HugeWaitingNights_StaysCappedWithoutOverflow() =>
        Assert.Equal(100 + 30, Priority.Score(ProgramCategory.A, int.MaxValue, isTimeCritical: false));

    [Fact]
    public void Score_TimeCritical_Adds50() =>
        Assert.Equal(100 + 30 + 50, Priority.Score(ProgramCategory.A, waitingNights: 20, isTimeCritical: true));

    [Fact]
    public void WaitingNights_UsesUtcSubmissionDateAndNightDate()
    {
        var submitted = Utc(2026, 3, 10, 23, 59);

        Assert.Equal(4, Priority.WaitingNights(submitted, new DateOnly(2026, 3, 14)));
        Assert.Equal(0, Priority.WaitingNights(submitted, new DateOnly(2026, 3, 10)));
        Assert.Equal(0, Priority.WaitingNights(submitted, new DateOnly(2026, 3, 1)));
    }

    [Fact]
    public void WeightedMinutes_IsScoreTimesDuration_AndValueDividesBy60()
    {
        var weighted = Priority.WeightedMinutes(score: 130, durationMinutes: 45);

        Assert.Equal(5850, weighted);
        Assert.Equal(97.5, Priority.ToValue(weighted));
    }

    [Fact]
    public void WeightedMinutes_LargeValues_DoNotOverflowInt() =>
        Assert.Equal(180L * int.MaxValue, Priority.WeightedMinutes(180, int.MaxValue));
}
