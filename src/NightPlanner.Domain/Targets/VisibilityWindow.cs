using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Targets;

/// <summary>
/// Input data: when the target is visible from the night's site. Stored as given, even if it extends past
/// the night bounds; I1 and I2 together restrict assignments to the intersection (see README → Assumptions).
/// </summary>
public sealed class VisibilityWindow
{
    public long Id { get; private set; }
    public long TargetId { get; private set; }
    public long NightId { get; private set; }
    public TimeInterval Interval { get; private set; }

    private VisibilityWindow() { }

    public VisibilityWindow(long targetId, long nightId, TimeInterval interval, long id = 0)
    {
        Id = id;
        TargetId = targetId;
        NightId = nightId;
        Interval = interval;
    }
}
