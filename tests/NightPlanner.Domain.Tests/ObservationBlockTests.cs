using NightPlanner.Domain.Common;
using NightPlanner.Domain.Observations;
using static NightPlanner.Domain.Tests.TestData;

namespace NightPlanner.Domain.Tests;

public sealed class ObservationBlockTests
{
    [Fact]
    public void Dependency_SameProgram_Succeeds()
    {
        var dependency = new Dependency(NewOb(id: 1), NewOb(id: 2), lagMinutes: 30);

        Assert.Equal((1L, 1L, 2L, 30),
            (dependency.ProgramId, dependency.PredecessorId, dependency.SuccessorId, dependency.LagMinutes));
    }

    [Fact]
    public void Dependency_OnItself_Throws()
    {
        var ob = NewOb(id: 1);

        Assert.Throws<DomainException>(() => new Dependency(ob, ob, 0));
        Assert.Throws<DomainException>(() => new Dependency(ob, NewOb(id: 1), 0));
    }

    [Fact]
    public void Dependency_AcrossPrograms_Throws() =>
        Assert.Throws<DomainException>(() => new Dependency(NewOb(programId: 1, id: 1), NewOb(programId: 2, id: 2), 0));

    [Fact]
    public void Dependency_NegativeLag_Throws() =>
        Assert.Throws<DomainException>(() => new Dependency(NewOb(id: 1), NewOb(id: 2), -1));

    [Fact]
    public void TimeConstraint_BoundsAreInclusive()
    {
        var constraint = new TimeConstraint(At("22:00"), At("22:30"));

        Assert.True(constraint.Allows(At("22:00")));
        Assert.True(constraint.Allows(At("22:30")));
        Assert.False(constraint.Allows(At("21:59")));
        Assert.False(constraint.Allows(At("22:31")));
    }

    [Fact]
    public void TimeConstraint_LatestBeforeEarliest_Throws() =>
        Assert.Throws<DomainException>(() => new TimeConstraint(At("22:30"), At("22:00")));

    [Fact]
    public void IsTimeCritical_FollowsConstraint()
    {
        Assert.False(NewOb().IsTimeCritical);
        Assert.True(NewOb(timeConstraint: new TimeConstraint(At("22:00"), At("23:00"))).IsTimeCritical);
    }

    [Theory]
    [InlineData(4, 50, 1.0)]
    [InlineData(481, 50, 1.0)]
    [InlineData(30, -1, 1.0)]
    [InlineData(30, 101, 1.0)]
    [InlineData(30, 50, 0.0)]
    [InlineData(30, 50, -1.0)]
    [InlineData(30, 50, double.PositiveInfinity)]
    [InlineData(30, 50, double.NaN)]
    [InlineData(30, double.NaN, 1.0)]
    public void Ctor_InvalidParameters_Throw(int duration, double maxCloud, double maxSeeing) =>
        Assert.Throws<DomainException>(() =>
            new ObservationBlock(1, 1, duration, ["imaging"], maxCloud, maxSeeing, null, Utc(2026, 3, 1, 0, 0)));

    [Theory]
    [InlineData(ObservationBlock.MinDurationMinutes)]
    [InlineData(ObservationBlock.MaxDurationMinutes)]
    public void Ctor_DurationAtBounds_Succeeds(int duration) =>
        Assert.Equal(duration, NewOb(duration: duration).DurationMinutes);

    [Fact]
    public void Ctor_SubmittedAtNotUtc_Throws() =>
        Assert.Throws<DomainException>(() =>
            new ObservationBlock(1, 1, 30, [], 50, 1, null, new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Local)));
}
