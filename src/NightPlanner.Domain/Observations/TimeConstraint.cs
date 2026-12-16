using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Observations;

/// <summary>Allowed start interval of a time-critical OB: EarliestStart &lt;= Start &lt;= LatestStart (I3, both ends inclusive).</summary>
public readonly record struct TimeConstraint
{
    public DateTime EarliestStart { get; }
    public DateTime LatestStart { get; }

    public TimeConstraint(DateTime earliestStart, DateTime latestStart)
    {
        Guard.UtcMinute(earliestStart, nameof(earliestStart));
        Guard.UtcMinute(latestStart, nameof(latestStart));
        if (latestStart < earliestStart)
            throw new DomainException($"LatestStart {latestStart:O} is before EarliestStart {earliestStart:O}.");
        EarliestStart = earliestStart;
        LatestStart = latestStart;
    }

    public bool Allows(DateTime start) => EarliestStart <= start && start <= LatestStart;
}
