using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Programs;

/// <summary>
/// Science program with a semester quota. Invariant: 0 &lt;= Used, 0 &lt;= Reserved,
/// Used + Reserved &lt;= Allocated. Reserved = minutes in published plans not yet executed.
/// Quota mutators are internal: they are driven only by <see cref="Observations.ObservationBlock"/> transitions.
/// </summary>
public sealed class ScienceProgram
{
    public long Id { get; private set; }
    public string Code { get; private set; } = null!;
    public long PiUserId { get; private set; }
    public ProgramCategory Category { get; private set; }
    public int AllocatedMinutes { get; private set; }
    public int UsedMinutes { get; private set; }
    public int ReservedMinutes { get; private set; }

    public int AvailableMinutes => AllocatedMinutes - UsedMinutes - ReservedMinutes;

    private ScienceProgram() { }

    public ScienceProgram(string code, long piUserId, ProgramCategory category, int allocatedMinutes, long id = 0)
    {
        Id = id;
        Code = Guard.NotBlank(code, nameof(code));
        PiUserId = piUserId;
        Category = Guard.Defined(category, nameof(category));
        AllocatedMinutes = Guard.NonNegative(allocatedMinutes, nameof(allocatedMinutes));
    }

    /// <summary>OB enters a published plan.</summary>
    internal void Reserve(int minutes)
    {
        Guard.Positive(minutes, nameof(minutes));
        if (minutes > AvailableMinutes)
            throw new QuotaExceededException(Id, minutes, AvailableMinutes);
        ReservedMinutes += minutes;
    }

    /// <summary>Scheduled OB leaves the plan (unscheduled, failed, withdrawn, cancelled).</summary>
    internal void ReleaseReservation(int minutes)
    {
        Guard.Positive(minutes, nameof(minutes));
        EnsureReserved(minutes);
        ReservedMinutes -= minutes;
    }

    /// <summary>OB completed: minutes move from Reserved to Used.</summary>
    internal void ConsumeReservation(int minutes)
    {
        Guard.Positive(minutes, nameof(minutes));
        EnsureReserved(minutes);
        ReservedMinutes -= minutes;
        UsedMinutes += minutes;
    }

    private void EnsureReserved(int minutes)
    {
        if (minutes > ReservedMinutes)
            throw new DomainException($"Program {Id}: cannot take {minutes} min from {ReservedMinutes} reserved min.");
    }
}
