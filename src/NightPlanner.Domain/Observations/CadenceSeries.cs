using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Observations;

public enum CadenceSeriesState
{
    Active = 1,
    Failed = 2,
}

/// <summary>
/// Repeated observations of one target (M12). Minimal on day 1 — only what the OB lifecycle needs
/// (an OB with a series can become Missed); period, tolerance and instance count arrive on day 12.
/// </summary>
public sealed class CadenceSeries
{
    public long Id { get; private set; }
    public long ProgramId { get; private set; }
    public long TargetId { get; private set; }
    public CadenceSeriesState State { get; private set; }

    private CadenceSeries() { }

    public CadenceSeries(long programId, long targetId, long id = 0)
    {
        Id = id;
        ProgramId = programId;
        TargetId = targetId;
        State = CadenceSeriesState.Active;
    }

    public void MarkFailed()
    {
        if (State != CadenceSeriesState.Active)
            throw new InvalidStateTransitionException(nameof(CadenceSeries), Id, State.ToString(), nameof(MarkFailed));
        State = CadenceSeriesState.Failed;
    }
}
