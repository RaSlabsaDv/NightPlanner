namespace NightPlanner.Domain.Common;

/// <summary>
/// Half-open UTC interval [Start, End) with minute precision and positive length of at most int.MaxValue minutes
/// (so <see cref="DurationMinutes"/> cannot overflow).
/// Touching intervals (a.End == b.Start) do not overlap.
/// </summary>
public readonly record struct TimeInterval
{
    public DateTime Start { get; }
    public DateTime End { get; }

    public TimeInterval(DateTime start, DateTime end)
    {
        Guard.UtcMinute(start, nameof(start));
        Guard.UtcMinute(end, nameof(end));
        if (end <= start)
            throw new DomainException($"Interval end {end:O} must be after start {start:O}.");
        if ((end.Ticks - start.Ticks) / TimeSpan.TicksPerMinute > int.MaxValue)
            throw new DomainException($"Interval {start:O}–{end:O} is longer than {int.MaxValue} minutes.");
        Start = start;
        End = end;
    }

    public static TimeInterval FromStart(DateTime start, int durationMinutes) =>
        new(start, start.AddMinutes(Guard.Positive(durationMinutes, nameof(durationMinutes))));

    public int DurationMinutes => (int)((End.Ticks - Start.Ticks) / TimeSpan.TicksPerMinute);

    public bool Overlaps(TimeInterval other) => Start < other.End && other.Start < End;

    public bool Contains(TimeInterval other) => Start <= other.Start && other.End <= End;

    public bool Contains(DateTime instant) => Start <= instant && instant < End;

    public override string ToString() => $"[{Start:yyyy-MM-ddTHH:mm}Z, {End:yyyy-MM-ddTHH:mm}Z)";
}
