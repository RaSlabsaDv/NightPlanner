using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Observations;

/// <summary>
/// "Successor may start no earlier than LagMinutes after Predecessor ends." Only within one program.
/// Acyclicity is a graph property checked on submission (M2), not by this entity.
/// </summary>
public sealed class Dependency
{
    /// <summary>Program of both OBs; lets the DB enforce "same program" with composite foreign keys.</summary>
    public long ProgramId { get; private set; }
    public long PredecessorId { get; private set; }
    public long SuccessorId { get; private set; }
    public int LagMinutes { get; private set; }

    private Dependency() { }

    public Dependency(ObservationBlock predecessor, ObservationBlock successor, int lagMinutes)
    {
        ArgumentNullException.ThrowIfNull(predecessor);
        ArgumentNullException.ThrowIfNull(successor);
        if (ReferenceEquals(predecessor, successor) || (predecessor.Id != 0 && predecessor.Id == successor.Id))
            throw new DomainException($"OB {predecessor.Id} cannot depend on itself.");
        if (predecessor.ProgramId != successor.ProgramId)
            throw new DomainException(
                $"Dependency {predecessor.Id} → {successor.Id} crosses programs {predecessor.ProgramId} and {successor.ProgramId}.");

        ProgramId = predecessor.ProgramId;
        PredecessorId = predecessor.Id;
        SuccessorId = successor.Id;
        LagMinutes = Guard.NonNegative(lagMinutes, nameof(lagMinutes));
    }
}
