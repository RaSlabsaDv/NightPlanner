using NightPlanner.Domain.Common;
using static NightPlanner.Domain.Tests.TestData;

namespace NightPlanner.Domain.Tests;

public sealed class TimeIntervalTests
{
    [Fact]
    public void Ctor_Valid_ComputesDuration() => Assert.Equal(60, Iv("22:00", "23:00").DurationMinutes);

    [Fact]
    public void Ctor_AcrossUtcMidnight_ComputesDuration() => Assert.Equal(150, Iv("23:30", "02:00").DurationMinutes);

    [Fact]
    public void Ctor_EndEqualsStart_Throws() =>
        Assert.Throws<DomainException>(() => new TimeInterval(At("22:00"), At("22:00")));

    [Fact]
    public void Ctor_EndBeforeStart_Throws() =>
        Assert.Throws<DomainException>(() => new TimeInterval(At("23:00"), At("22:00")));

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public void Ctor_NonUtc_Throws(DateTimeKind kind)
    {
        var start = DateTime.SpecifyKind(At("22:00"), kind);
        Assert.Throws<DomainException>(() => new TimeInterval(start, At("23:00")));
    }

    [Fact]
    public void Ctor_SubMinutePrecision_Throws() =>
        Assert.Throws<DomainException>(() => new TimeInterval(At("22:00").AddSeconds(30), At("23:00")));

    [Fact]
    public void FromStart_NonPositiveDuration_Throws() =>
        Assert.Throws<DomainException>(() => TimeInterval.FromStart(At("22:00"), 0));

    [Fact]
    public void Overlaps_Touching_IsFalseBothWays()
    {
        // Spec §2: 22:00–23:00 and 23:00–23:30 do not overlap.
        var a = Iv("22:00", "23:00");
        var b = Iv("23:00", "23:30");

        Assert.False(a.Overlaps(b));
        Assert.False(b.Overlaps(a));
    }

    [Theory]
    [InlineData("22:00", "23:00", "22:59", "23:30")] // partial
    [InlineData("22:00", "23:00", "22:10", "22:20")] // nested
    [InlineData("22:00", "23:00", "22:00", "23:00")] // identical
    [InlineData("23:30", "01:00", "00:00", "00:30")] // across midnight
    public void Overlaps_Intersecting_IsTrueBothWays(string aFrom, string aTo, string bFrom, string bTo)
    {
        var a = Iv(aFrom, aTo);
        var b = Iv(bFrom, bTo);

        Assert.True(a.Overlaps(b));
        Assert.True(b.Overlaps(a));
    }

    [Fact]
    public void Overlaps_Disjoint_IsFalse() => Assert.False(Iv("22:00", "23:00").Overlaps(Iv("23:01", "23:30")));

    [Theory]
    [InlineData("22:00", "23:00", true)]  // equal — duration == window
    [InlineData("22:30", "23:00", true)]  // touches the end inside
    [InlineData("21:59", "22:30", false)]
    [InlineData("22:30", "23:01", false)]
    public void Contains_Interval(string from, string to, bool expected) =>
        Assert.Equal(expected, Iv("22:00", "23:00").Contains(Iv(from, to)));

    [Fact]
    public void Contains_Instant_IsHalfOpen()
    {
        var interval = Iv("22:00", "23:00");

        Assert.True(interval.Contains(At("22:00")));
        Assert.True(interval.Contains(At("22:59")));
        Assert.False(interval.Contains(At("23:00")));
    }

    [Fact]
    public void Ctor_LongerThanIntMinutes_Throws()
    {
        // DurationMinutes is an int: a longer interval would overflow to a negative duration and pass length guards.
        var start = Utc(2000, 1, 1, 0, 0);

        Assert.Throws<DomainException>(() => new TimeInterval(start, start.AddMinutes((double)int.MaxValue + 1)));
    }

    [Fact]
    public void Ctor_DateTimeMinValue_Throws()
    {
        // Npgsql writes DateTime.MinValue/MaxValue as -infinity/infinity, which the database rejects: the domain
        // must not accept them as real instants either.
        var min = DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc);

        Assert.Throws<DomainException>(() => TimeInterval.FromStart(min, 60));
    }

    [Fact]
    public void Ctor_ExactlyIntMaxMinutes_IsAllowed()
    {
        var start = Utc(2000, 1, 1, 0, 0);

        Assert.Equal(int.MaxValue, new TimeInterval(start, start.AddMinutes(int.MaxValue)).DurationMinutes);
    }

    [Fact]
    public void Equality_IsByValue() => Assert.Equal(Iv("22:00", "23:00"), Iv("22:00", "23:00"));
}
