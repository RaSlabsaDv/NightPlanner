using NightPlanner.Domain.Common;
using NightPlanner.Domain.Weather;
using static NightPlanner.Domain.Tests.TestData;

namespace NightPlanner.Domain.Tests;

public sealed class ForecastIntervalTests
{
    [Fact]
    public void Interval_IsOneHourFromHourStart() =>
        Assert.Equal(Iv("23:00", "00:00"), Forecast(At("23:00")).Interval);

    [Fact]
    public void Ctor_NotAlignedToHour_Throws() =>
        Assert.Throws<DomainException>(() => Forecast(At("23:30")));

    [Theory]
    [InlineData(85.0, 15.0, false)] // both exactly at the threshold: open
    [InlineData(85.1, 0.0, true)]
    [InlineData(0.0, 15.1, true)]
    public void IsSiteClosed_StrictThresholds(double humidity, double wind, bool closed) =>
        Assert.Equal(closed, Forecast(At("23:00"), humidity, wind).IsSiteClosed);

    [Theory]
    [InlineData(-1, 1, 50, 5)]
    [InlineData(101, 1, 50, 5)]
    [InlineData(10, -0.1, 50, 5)]
    [InlineData(10, 1, 101, 5)]
    [InlineData(10, 1, 50, -1)]
    [InlineData(double.NaN, 1, 50, 5)]
    [InlineData(10, double.NaN, 50, 5)]
    [InlineData(10, double.PositiveInfinity, 50, 5)]
    [InlineData(10, 1, double.NaN, 5)]
    [InlineData(10, 1, 50, double.NaN)]
    [InlineData(10, 1, 50, double.PositiveInfinity)]
    public void Ctor_OutOfRangeValues_Throw(double cloud, double seeing, double humidity, double wind) =>
        Assert.Throws<DomainException>(() => new ForecastInterval(1, At("23:00"), cloud, seeing, humidity, wind));

    private static ForecastInterval Forecast(DateTime hour, double humidity = 50, double wind = 5) =>
        new(siteId: 1, hour, cloudCoverPercent: 20, seeingArcsec: 1.0, humidity, wind);
}
