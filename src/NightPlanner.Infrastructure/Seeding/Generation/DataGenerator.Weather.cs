using NightPlanner.Domain.Common;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Weather;

namespace NightPlanner.Infrastructure.Seeding.Generation;

internal sealed partial class DataGenerator
{
    private sealed record WeatherResult(
        List<NightInterval> ClosureEpisodes,
        List<long> NightsClosedAllNight,
        List<NightInterval> Gaps,
        List<long> NightsWithoutForecast);

    /// <summary>
    /// Hourly forecast rows for every whole hour that intersects a night — including the partial first and last
    /// hours (night 18:37–05:12 → hours 18:00 … 05:00). Values follow a per-site random walk in integer tenths;
    /// the walk is drawn for every hour, also for deliberately missing ones, so hard cases do not shift other data.
    /// </summary>
    private WeatherResult GenerateForecasts()
    {
        var result = new WeatherResult([], [], [], []);
        for (var s = 0; s < _sites.Count; s++)
        {
            var walk = Rng("forecast", s);
            var cases = Rng("forecast.cases", s);
            int cloud = 300, seeing = 12, humidity = 450, wind = 50; // tenths: 30 %, 1.2″, 45 %, 5.0 m/s

            var closureNight = HardCaseNight(s, ClosureNight);
            var gapNight = HardCaseNight(s, GapNight);
            var closedNight = HardCaseNight(s, ClosedAllNight);
            var emptyNight = HardCaseNight(s, NoForecastNight);
            var closureStart = 1;
            var closureLength = cases.Next(2, 5);
            var gapStart = 2;
            var gapLength = cases.Next(1, 3);

            for (var n = 0; n < _nightsBySite[s].Count; n++)
            {
                var night = _nightsBySite[s][n];
                var hours = NightHours(night);
                for (var h = 0; h < hours.Count; h++)
                {
                    cloud = Math.Clamp(cloud + walk.Next(-80, 81), 5, 1000);
                    seeing = Math.Clamp(seeing + walk.Next(-2, 3), 5, 30);
                    humidity = Math.Clamp(humidity + walk.Next(-30, 31), 100, 850);
                    wind = Math.Clamp(wind + walk.Next(-15, 16), 0, 150);
                    var closedHumidity = 860 + walk.Next(0, 131); // 86.0–99.0 %
                    var closedWind = 160 + walk.Next(0, 91);      // 16.0–25.0 m/s

                    var hourHumidity = humidity;
                    var hourWind = wind;
                    if (n == emptyNight)
                        continue;
                    if (n == gapNight && h >= gapStart && h < gapStart + gapLength)
                        continue;
                    if (n == closureNight && h >= closureStart && h < closureStart + closureLength)
                        hourHumidity = closedHumidity;
                    if (n == closedNight)
                        hourWind = closedWind;

                    _forecasts.Add(new ForecastInterval(
                        night.SiteId, hours[h], cloud / 10.0, seeing / 10.0, hourHumidity / 10.0, hourWind / 10.0,
                        id: _forecasts.Count + 1));
                }

                if (n == closureNight)
                    result.ClosureEpisodes.Add(HourSpan(night, hours, closureStart, closureLength));
                if (n == gapNight)
                    result.Gaps.Add(HourSpan(night, hours, gapStart, gapLength));
                if (n == closedNight)
                    result.NightsClosedAllNight.Add(night.Id);
                if (n == emptyNight)
                {
                    result.Gaps.Add(HourSpan(night, hours, 0, hours.Count));
                    result.NightsWithoutForecast.Add(night.Id);
                }
            }
        }
        return result;
    }

    /// <summary>Start of every whole UTC hour that intersects [night.Start, night.End).</summary>
    internal static List<DateTime> NightHours(Night night)
    {
        var first = FloorToHour(night.Interval.Start);
        var last = FloorToHour(night.Interval.End.AddMinutes(-1));
        var hours = new List<DateTime>();
        for (var hour = first; hour <= last; hour = hour.AddHours(1))
            hours.Add(hour);
        return hours;
    }

    private static DateTime FloorToHour(DateTime value) =>
        new(value.Ticks - (value.Ticks % TimeSpan.TicksPerHour), DateTimeKind.Utc);

    private static NightInterval HourSpan(Night night, List<DateTime> hours, int first, int count) =>
        new(night.SiteId, night.Id, new TimeInterval(hours[first], hours[first + count - 1].AddHours(1)));
}
