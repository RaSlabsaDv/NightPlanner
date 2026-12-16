using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Weather;

/// <summary>Hourly forecast for a site; unique per (SiteId, HourStart). A newer forecast for the same hour replaces it.</summary>
public sealed class ForecastInterval
{
    public const double ClosedAboveHumidityPercent = 85;
    public const double ClosedAboveWindSpeedMps = 15;

    public long Id { get; private set; }
    public long SiteId { get; private set; }
    public DateTime HourStart { get; private set; }
    public double CloudCoverPercent { get; private set; }
    public double SeeingArcsec { get; private set; }
    public double HumidityPercent { get; private set; }
    public double WindSpeedMps { get; private set; }

    public TimeInterval Interval => TimeInterval.FromStart(HourStart, 60);

    /// <summary>Site is closed if humidity &gt; 85 % or wind &gt; 15 m/s (strict inequalities, per spec).</summary>
    public bool IsSiteClosed => HumidityPercent > ClosedAboveHumidityPercent || WindSpeedMps > ClosedAboveWindSpeedMps;

    private ForecastInterval() { }

    public ForecastInterval(
        long siteId,
        DateTime hourStart,
        double cloudCoverPercent,
        double seeingArcsec,
        double humidityPercent,
        double windSpeedMps,
        long id = 0)
    {
        Guard.UtcMinute(hourStart, nameof(hourStart));
        if (hourStart.Ticks % TimeSpan.TicksPerHour != 0)
            throw new DomainException($"Forecast hour {hourStart:O} must start on a whole hour.");

        Id = id;
        SiteId = siteId;
        HourStart = hourStart;
        CloudCoverPercent = Guard.InRange(cloudCoverPercent, 0, 100, nameof(cloudCoverPercent));
        SeeingArcsec = Guard.InRange(seeingArcsec, 0, double.MaxValue, nameof(seeingArcsec));
        HumidityPercent = Guard.InRange(humidityPercent, 0, 100, nameof(humidityPercent));
        WindSpeedMps = Guard.InRange(windSpeedMps, 0, double.MaxValue, nameof(windSpeedMps));
    }
}
