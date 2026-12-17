using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Sites;

/// <summary>
/// Observing night of a site, identified by (SiteId, NightDate). NightDate is the local date the night
/// starts on and may differ from <c>Interval.Start</c>'s UTC date (nights can cross UTC midnight).
/// </summary>
public sealed class Night
{
    public const int MaxDurationMinutes = 24 * 60;

    public long Id { get; private set; }
    public long SiteId { get; private set; }
    public DateOnly NightDate { get; private set; }
    public TimeInterval Interval { get; private set; }

    private Night() { }

    public Night(long siteId, DateOnly nightDate, TimeInterval interval, long id = 0)
    {
        if (interval.DurationMinutes > MaxDurationMinutes)
            throw new DomainException($"Night {nightDate} lasts {interval.DurationMinutes} min, more than 24 h.");
        Id = id;
        SiteId = siteId;
        NightDate = Guard.RealDate(nightDate, nameof(nightDate));
        Interval = interval;
    }
}
