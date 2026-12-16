using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Planning;

public enum NightPlanStatus
{
    Draft = 1,
    Published = 2,
    Closed = 3,
}

/// <summary>
/// Assignments of OBs to the telescopes of one site for one night. The site is taken from the night
/// (no SiteId column). Draft → Published → Closed; at most one Published plan per night (DB partial index).
/// Placement rules (I1–I14) are not checked here: they live in Scheduling and run before any change.
/// </summary>
public sealed class NightPlan
{
    private readonly List<Assignment> _assignments = [];

    public long Id { get; private set; }
    public long NightId { get; private set; }
    public NightPlanStatus Status { get; private set; }
    public IReadOnlyList<Assignment> Assignments => _assignments;

    private NightPlan() { }

    public NightPlan(long nightId, long id = 0)
    {
        Id = id;
        NightId = nightId;
        Status = NightPlanStatus.Draft;
    }

    public Assignment AddAssignment(long obId, long telescopeId, long instrumentId, TimeInterval interval)
    {
        EnsureEditable(nameof(AddAssignment));
        var assignment = new Assignment(Id, obId, telescopeId, instrumentId, interval);
        _assignments.Add(assignment);
        return assignment;
    }

    public void RemoveAssignment(Assignment assignment)
    {
        EnsureEditable(nameof(RemoveAssignment));
        if (!_assignments.Remove(assignment))
            throw new DomainException($"Plan {Id} has no assignment for OB {assignment.ObId}.");
    }

    public void Publish()
    {
        if (Status != NightPlanStatus.Draft)
            throw new InvalidStateTransitionException(nameof(NightPlan), Id, Status.ToString(), nameof(Publish));
        Status = NightPlanStatus.Published;
    }

    public void Close()
    {
        if (Status != NightPlanStatus.Published)
            throw new InvalidStateTransitionException(nameof(NightPlan), Id, Status.ToString(), nameof(Close));
        Status = NightPlanStatus.Closed;
    }

    private void EnsureEditable(string action)
    {
        if (Status == NightPlanStatus.Closed)
            throw new InvalidStateTransitionException(nameof(NightPlan), Id, Status.ToString(), action);
    }
}
