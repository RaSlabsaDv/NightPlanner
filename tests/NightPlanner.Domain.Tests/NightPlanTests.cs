using NightPlanner.Domain.Common;
using NightPlanner.Domain.Planning;
using static NightPlanner.Domain.Tests.TestData;

namespace NightPlanner.Domain.Tests;

public sealed class NightPlanTests
{
    [Fact]
    public void New_IsDraft() => Assert.Equal(NightPlanStatus.Draft, new NightPlan(nightId: 1).Status);

    [Fact]
    public void Publish_ThenClose_Succeeds()
    {
        var plan = new NightPlan(1);

        plan.Publish();
        Assert.Equal(NightPlanStatus.Published, plan.Status);

        plan.Close();
        Assert.Equal(NightPlanStatus.Closed, plan.Status);
    }

    [Fact]
    public void Close_Draft_Throws() => Assert.Throws<InvalidStateTransitionException>(new NightPlan(1).Close);

    [Fact]
    public void Publish_Twice_Throws()
    {
        var plan = new NightPlan(1);
        plan.Publish();

        Assert.Throws<InvalidStateTransitionException>(plan.Publish);
    }

    [Fact]
    public void Publish_Closed_Throws()
    {
        var plan = new NightPlan(1);
        plan.Publish();
        plan.Close();

        Assert.Throws<InvalidStateTransitionException>(plan.Publish);
        Assert.Throws<InvalidStateTransitionException>(plan.Close);
    }

    [Fact]
    public void AddAndRemoveAssignment_DraftAndPublished_Succeed()
    {
        var plan = new NightPlan(1, id: 5);
        var a = plan.AddAssignment(obId: 100, telescopeId: 2, instrumentId: 3, Iv("22:00", "23:00"));
        plan.Publish();
        var b = plan.AddAssignment(obId: 101, telescopeId: 2, instrumentId: 3, Iv("23:00", "23:30"));

        plan.RemoveAssignment(a);

        Assert.Equal([b], plan.Assignments);
        Assert.Equal(5, b.PlanId);
    }

    [Fact]
    public void RemoveAssignment_NotInPlan_Throws()
    {
        var plan = new NightPlan(1);
        var other = new NightPlan(2).AddAssignment(100, 2, 3, Iv("22:00", "23:00"));

        Assert.Throws<DomainException>(() => plan.RemoveAssignment(other));
    }

    [Fact]
    public void AddAssignment_Closed_Throws()
    {
        var plan = new NightPlan(1);
        plan.Publish();
        plan.Close();

        Assert.Throws<InvalidStateTransitionException>(() => plan.AddAssignment(100, 2, 3, Iv("22:00", "23:00")));
    }
}
