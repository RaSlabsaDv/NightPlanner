using NightPlanner.Domain.Common;
using NightPlanner.Domain.Programs;

namespace NightPlanner.Domain.Observations;

/// <summary>
/// Observation block with the lifecycle of spec table 2.1. Every transition that touches the quota takes the
/// owning <see cref="ScienceProgram"/> so state and quota change together; any other transition throws
/// <see cref="InvalidStateTransitionException"/> and leaves both untouched.
/// </summary>
public sealed class ObservationBlock
{
    /// <summary>The third failure abandons the OB.</summary>
    public const int MaxFailures = 3;

    public const int MinDurationMinutes = 5;
    public const int MaxDurationMinutes = 480;

    private string[] _requiredCapabilities = [];

    public long Id { get; private set; }
    public long ProgramId { get; private set; }
    public long TargetId { get; private set; }
    public long? CadenceSeriesId { get; private set; }
    public int DurationMinutes { get; private set; }

    /// <summary>Distinct, ordinally sorted.</summary>
    public IReadOnlyList<string> RequiredCapabilities => _requiredCapabilities;

    public double MaxCloudCoverPercent { get; private set; }
    public double MaxSeeingArcsec { get; private set; }
    public TimeConstraint? TimeConstraint { get; private set; }
    public DateTime SubmittedAt { get; private set; }

    public ObservationBlockState State { get; private set; }
    public int FailureCount { get; private set; }
    public UnscheduleReason? LastUnscheduleReason { get; private set; }
    public DateTime? CompletedAt { get; private set; }

    /// <summary>Set exactly when the OB is Cancelled.</summary>
    public CancellationReason? CancellationReason { get; private set; }

    /// <summary>The withdrawn OB whose withdrawal cascaded to this one; set exactly when the reason is Cascade.</summary>
    public long? CancelledByObId { get; private set; }

    public bool IsTimeCritical => TimeConstraint.HasValue;

    private ObservationBlock() { }

    public ObservationBlock(
        long programId,
        long targetId,
        int durationMinutes,
        IEnumerable<string> requiredCapabilities,
        double maxCloudCoverPercent,
        double maxSeeingArcsec,
        TimeConstraint? timeConstraint,
        DateTime submittedAt,
        long? cadenceSeriesId = null,
        long id = 0)
    {
        Id = id;
        ProgramId = programId;
        TargetId = targetId;
        DurationMinutes = Guard.InRange(durationMinutes, MinDurationMinutes, MaxDurationMinutes, nameof(durationMinutes));
        _requiredCapabilities = Capabilities.Normalize(requiredCapabilities);
        MaxCloudCoverPercent = Guard.InRange(maxCloudCoverPercent, 0, 100, nameof(maxCloudCoverPercent));
        MaxSeeingArcsec = Guard.Positive(maxSeeingArcsec, nameof(maxSeeingArcsec));
        TimeConstraint = timeConstraint;
        SubmittedAt = Guard.UtcMinute(submittedAt, nameof(submittedAt));
        CadenceSeriesId = cadenceSeriesId;
        State = ObservationBlockState.Pending;
    }

    /// <summary>Pending → Scheduled: the OB is in a plan being published. Reserves the duration.</summary>
    public void Schedule(ScienceProgram program)
    {
        EnsureState(nameof(Schedule), ObservationBlockState.Pending);
        EnsureOwner(program);
        program.Reserve(DurationMinutes);
        State = ObservationBlockState.Scheduled;
    }

    /// <summary>Scheduled → Pending: preempted by ToO, removed for weather/maintenance, or removed manually.</summary>
    public void Unschedule(ScienceProgram program, UnscheduleReason reason)
    {
        EnsureState(nameof(Unschedule), ObservationBlockState.Scheduled);
        EnsureOwner(program);
        Guard.Defined(reason, nameof(reason));
        program.ReleaseReservation(DurationMinutes);
        LastUnscheduleReason = reason;
        State = ObservationBlockState.Pending;
    }

    /// <summary>Scheduled → InProgress: the operator started the observation.</summary>
    public void Start()
    {
        EnsureState(nameof(Start), ObservationBlockState.Scheduled);
        State = ObservationBlockState.InProgress;
    }

    /// <summary>InProgress → Completed: reserved minutes become used minutes.</summary>
    public void Complete(ScienceProgram program, DateTime completedAt)
    {
        EnsureState(nameof(Complete), ObservationBlockState.InProgress);
        EnsureOwner(program);
        Guard.UtcMinute(completedAt, nameof(completedAt));
        program.ConsumeReservation(DurationMinutes);
        CompletedAt = completedAt;
        State = ObservationBlockState.Completed;
    }

    /// <summary>
    /// InProgress → Pending: failure count +1, reservation released, nothing consumed.
    /// The <see cref="MaxFailures"/>-th failure moves the OB to Abandoned instead.
    /// </summary>
    public void Fail(ScienceProgram program)
    {
        EnsureState(nameof(Fail), ObservationBlockState.InProgress);
        EnsureOwner(program);
        program.ReleaseReservation(DurationMinutes);
        FailureCount++;
        State = FailureCount >= MaxFailures ? ObservationBlockState.Abandoned : ObservationBlockState.Pending;
    }

    /// <summary>Pending | Scheduled → Withdrawn by the PI. Releases the reservation if it was Scheduled.</summary>
    public void Withdraw(ScienceProgram program)
    {
        EnsureState(nameof(Withdraw), ObservationBlockState.Pending, ObservationBlockState.Scheduled);
        EnsureOwner(program);
        ReleaseIfScheduled(program);
        State = ObservationBlockState.Withdrawn;
    }

    /// <summary>
    /// Pending | Scheduled → Cancelled because <paramref name="cascadeRootObId"/> (a direct or transitive
    /// predecessor) was withdrawn. Releases the reservation if it was Scheduled.
    /// </summary>
    public void Cancel(ScienceProgram program, long cascadeRootObId)
    {
        EnsureState(nameof(Cancel), ObservationBlockState.Pending, ObservationBlockState.Scheduled);
        EnsureOwner(program);
        if (cascadeRootObId <= 0 || cascadeRootObId == Id)
            throw new DomainException($"OB {Id}: invalid cascade root {cascadeRootObId}.");
        ReleaseIfScheduled(program);
        CancellationReason = Observations.CancellationReason.Cascade;
        CancelledByObId = cascadeRootObId;
        State = ObservationBlockState.Cancelled;
    }

    /// <summary>Pending → Missed: only for a series instance whose night interval passed (M12).</summary>
    public void Miss()
    {
        EnsureState(nameof(Miss), ObservationBlockState.Pending);
        if (CadenceSeriesId is null)
            throw new InvalidStateTransitionException(nameof(ObservationBlock), Id, $"{State} (not a series instance)", nameof(Miss));
        State = ObservationBlockState.Missed;
    }

    private void ReleaseIfScheduled(ScienceProgram program)
    {
        if (State == ObservationBlockState.Scheduled)
            program.ReleaseReservation(DurationMinutes);
    }

    private void EnsureState(string action, ObservationBlockState allowed)
    {
        if (State != allowed)
            throw new InvalidStateTransitionException(nameof(ObservationBlock), Id, State.ToString(), action);
    }

    private void EnsureState(string action, ObservationBlockState allowed1, ObservationBlockState allowed2)
    {
        if (State != allowed1 && State != allowed2)
            throw new InvalidStateTransitionException(nameof(ObservationBlock), Id, State.ToString(), action);
    }

    private void EnsureOwner(ScienceProgram program)
    {
        ArgumentNullException.ThrowIfNull(program);
        if (program.Id != ProgramId)
            throw new DomainException($"OB {Id} belongs to program {ProgramId}, not {program.Id}.");
    }
}
