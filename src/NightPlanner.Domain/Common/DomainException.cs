namespace NightPlanner.Domain.Common;

/// <summary>An operation would put a domain object into an invalid state.</summary>
public class DomainException(string message) : Exception(message);

/// <summary>A state transition that the entity's lifecycle does not allow.</summary>
public sealed class InvalidStateTransitionException(string entity, long entityId, string from, string action)
    : DomainException($"{entity} {entityId}: '{action}' is not allowed in state {from}.")
{
    public string Entity { get; } = entity;
    public long EntityId { get; } = entityId;
    public string From { get; } = from;
    public string Action { get; } = action;
}

/// <summary>A quota change would break UsedMinutes + ReservedMinutes &lt;= AllocatedMinutes (I9).</summary>
public sealed class QuotaExceededException(long programId, int requestedMinutes, int availableMinutes)
    : DomainException($"Program {programId}: {requestedMinutes} min requested, {availableMinutes} min available.")
{
    public long ProgramId { get; } = programId;
    public int RequestedMinutes { get; } = requestedMinutes;
    public int AvailableMinutes { get; } = availableMinutes;
}
