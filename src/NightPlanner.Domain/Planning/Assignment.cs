using NightPlanner.Domain.Common;

namespace NightPlanner.Domain.Planning;

/// <summary>OB + telescope + instrument + [Start, End). Created and removed only through <see cref="NightPlan"/>.</summary>
public sealed class Assignment
{
    public long Id { get; private set; }
    public long PlanId { get; private set; }
    public long ObId { get; private set; }
    public long TelescopeId { get; private set; }
    public long InstrumentId { get; private set; }
    public TimeInterval Interval { get; private set; }

    private Assignment() { }

    internal Assignment(long planId, long obId, long telescopeId, long instrumentId, TimeInterval interval)
    {
        PlanId = planId;
        ObId = obId;
        TelescopeId = telescopeId;
        InstrumentId = instrumentId;
        Interval = interval;
    }
}
