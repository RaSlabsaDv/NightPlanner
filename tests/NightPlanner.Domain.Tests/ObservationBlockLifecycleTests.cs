using NightPlanner.Domain.Common;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Programs;
using static NightPlanner.Domain.Tests.TestData;

namespace NightPlanner.Domain.Tests;

public sealed class ObservationBlockLifecycleTests
{
    private const int Duration = 30;
    private const long RootObId = 99;

    public enum Action { Schedule, Unschedule, Start, Complete, Fail, Withdraw, Cancel, Miss }

    /// <summary>Spec table 2.1 — the only allowed (state, action) pairs.</summary>
    private static readonly HashSet<(ObservationBlockState, Action)> Allowed =
    [
        (ObservationBlockState.Pending, Action.Schedule),
        (ObservationBlockState.Scheduled, Action.Unschedule),
        (ObservationBlockState.Scheduled, Action.Start),
        (ObservationBlockState.InProgress, Action.Complete),
        (ObservationBlockState.InProgress, Action.Fail),
        (ObservationBlockState.Pending, Action.Withdraw),
        (ObservationBlockState.Scheduled, Action.Withdraw),
        (ObservationBlockState.Pending, Action.Cancel),
        (ObservationBlockState.Scheduled, Action.Cancel),
        (ObservationBlockState.Pending, Action.Miss),
    ];

    public static TheoryData<ObservationBlockState, Action> InvalidTransitions()
    {
        var data = new TheoryData<ObservationBlockState, Action>();
        foreach (var state in Enum.GetValues<ObservationBlockState>())
        {
            foreach (var action in Enum.GetValues<Action>())
            {
                if (!Allowed.Contains((state, action)))
                    data.Add(state, action);
            }
        }
        return data;
    }

    [Fact]
    public void InvalidTransitions_CoverEveryPairOutsideTable21()
    {
        var states = Enum.GetValues<ObservationBlockState>().Length;
        var actions = Enum.GetValues<Action>().Length;
        Assert.Equal(states * actions - Allowed.Count, InvalidTransitions().Count);
    }

    [Theory]
    [MemberData(nameof(InvalidTransitions))]
    public void Transition_NotInTable21_ThrowsAndChangesNothing(ObservationBlockState state, Action action)
    {
        var (ob, program) = InState(state);
        var before = (ob.State, ob.FailureCount, ob.CompletedAt, ob.CancellationReason, ob.CancelledByObId,
            program.UsedMinutes, program.ReservedMinutes);

        var ex = Assert.Throws<InvalidStateTransitionException>(() => Apply(ob, program, action));

        Assert.Equal(state.ToString(), ex.From);
        Assert.Equal(before, (ob.State, ob.FailureCount, ob.CompletedAt, ob.CancellationReason, ob.CancelledByObId,
            program.UsedMinutes, program.ReservedMinutes));
    }

    [Fact]
    public void New_IsPending()
    {
        var ob = NewOb();

        Assert.Equal(ObservationBlockState.Pending, ob.State);
        Assert.Equal(0, ob.FailureCount);
    }

    [Fact]
    public void Schedule_FromPending_ReservesDuration()
    {
        var (ob, program) = InState(ObservationBlockState.Pending);

        ob.Schedule(program);

        Assert.Equal(ObservationBlockState.Scheduled, ob.State);
        Assert.Equal(Duration, program.ReservedMinutes);
        Assert.Equal(0, program.UsedMinutes);
    }

    [Fact]
    public void Schedule_QuotaExactlyAtLimit_Succeeds()
    {
        var program = NewProgram(allocated: Duration);
        var ob = NewOb(duration: Duration);

        ob.Schedule(program);

        Assert.Equal(0, program.AvailableMinutes);
    }

    [Fact]
    public void Schedule_QuotaExceeded_ThrowsAndStaysPending()
    {
        var program = NewProgram(allocated: Duration - 1);
        var ob = NewOb(duration: Duration);

        Assert.Throws<QuotaExceededException>(() => ob.Schedule(program));

        Assert.Equal(ObservationBlockState.Pending, ob.State);
        Assert.Equal(0, program.ReservedMinutes);
    }

    [Theory]
    [InlineData(UnscheduleReason.PreemptedByToO)]
    [InlineData(UnscheduleReason.Weather)]
    [InlineData(UnscheduleReason.Maintenance)]
    [InlineData(UnscheduleReason.ManualRemoval)]
    public void Unschedule_FromScheduled_ReleasesAndStoresReason(UnscheduleReason reason)
    {
        var (ob, program) = InState(ObservationBlockState.Scheduled);

        ob.Unschedule(program, reason);

        Assert.Equal(ObservationBlockState.Pending, ob.State);
        Assert.Equal(reason, ob.LastUnscheduleReason);
        Assert.Equal(0, program.ReservedMinutes);
    }

    [Fact]
    public void Start_FromScheduled_KeepsReservation()
    {
        var (ob, program) = InState(ObservationBlockState.Scheduled);

        ob.Start();

        Assert.Equal(ObservationBlockState.InProgress, ob.State);
        Assert.Equal(Duration, program.ReservedMinutes);
    }

    [Fact]
    public void Complete_FromInProgress_MovesReservedToUsed()
    {
        var (ob, program) = InState(ObservationBlockState.InProgress);
        var at = At("23:15");

        ob.Complete(program, at);

        Assert.Equal(ObservationBlockState.Completed, ob.State);
        Assert.Equal(at, ob.CompletedAt);
        Assert.Equal(0, program.ReservedMinutes);
        Assert.Equal(Duration, program.UsedMinutes);
    }

    [Fact]
    public void Fail_FirstAndSecond_ReturnToPendingWithoutConsumingQuota()
    {
        var (ob, program) = InState(ObservationBlockState.InProgress);

        ob.Fail(program);
        Assert.Equal((ObservationBlockState.Pending, 1), (ob.State, ob.FailureCount));

        ob.Schedule(program);
        ob.Start();
        ob.Fail(program);
        Assert.Equal((ObservationBlockState.Pending, 2), (ob.State, ob.FailureCount));

        Assert.Equal(0, program.ReservedMinutes);
        Assert.Equal(0, program.UsedMinutes);
    }

    [Fact]
    public void Fail_Third_Abandons()
    {
        var (ob, program) = InState(ObservationBlockState.Abandoned);

        Assert.Equal(ObservationBlock.MaxFailures, ob.FailureCount);
        Assert.Equal(0, program.ReservedMinutes);
        Assert.Equal(0, program.UsedMinutes);
    }

    [Theory]
    [InlineData(ObservationBlockState.Pending, 0)]
    [InlineData(ObservationBlockState.Scheduled, Duration)]
    public void Withdraw_ReleasesOnlyIfScheduled(ObservationBlockState from, int reservedBefore)
    {
        var (ob, program) = InState(from);
        Assert.Equal(reservedBefore, program.ReservedMinutes);

        ob.Withdraw(program);

        Assert.Equal(ObservationBlockState.Withdrawn, ob.State);
        Assert.Equal(0, program.ReservedMinutes);
    }

    [Theory]
    [InlineData(ObservationBlockState.Pending, 0)]
    [InlineData(ObservationBlockState.Scheduled, Duration)]
    public void Cancel_ReleasesOnlyIfScheduledAndStoresCascadeRoot(ObservationBlockState from, int reservedBefore)
    {
        var (ob, program) = InState(from);
        Assert.Equal(reservedBefore, program.ReservedMinutes);

        ob.Cancel(program, RootObId);

        Assert.Equal(ObservationBlockState.Cancelled, ob.State);
        Assert.Equal(CancellationReason.Cascade, ob.CancellationReason);
        Assert.Equal(RootObId, ob.CancelledByObId);
        Assert.Equal(0, program.ReservedMinutes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(100)] // the OB itself
    public void Cancel_InvalidCascadeRoot_Throws(long root)
    {
        var (ob, program) = InState(ObservationBlockState.Pending);

        Assert.Throws<DomainException>(() => ob.Cancel(program, root));
        Assert.Equal(ObservationBlockState.Pending, ob.State);
        Assert.Null(ob.CancellationReason);
    }

    [Fact]
    public void Miss_SeriesInstanceFromPending_BecomesMissed()
    {
        var (ob, _) = InState(ObservationBlockState.Pending);

        ob.Miss();

        Assert.Equal(ObservationBlockState.Missed, ob.State);
    }

    [Fact]
    public void Miss_NotASeriesInstance_Throws()
    {
        var ob = NewOb(seriesId: null);

        Assert.Throws<InvalidStateTransitionException>(ob.Miss);
        Assert.Equal(ObservationBlockState.Pending, ob.State);
    }

    [Theory]
    [InlineData(ObservationBlockState.Pending, Action.Schedule)]
    [InlineData(ObservationBlockState.Scheduled, Action.Unschedule)]
    [InlineData(ObservationBlockState.InProgress, Action.Complete)]
    [InlineData(ObservationBlockState.InProgress, Action.Fail)]
    [InlineData(ObservationBlockState.Scheduled, Action.Withdraw)]
    [InlineData(ObservationBlockState.Scheduled, Action.Cancel)]
    public void QuotaTransition_ForeignProgram_ThrowsAndChangesNothing(ObservationBlockState state, Action action)
    {
        var (ob, program) = InState(state);
        var foreign = NewProgram(id: 2);

        Assert.Throws<DomainException>(() => Apply(ob, foreign, action));

        Assert.Equal(state, ob.State);
        Assert.Equal(0, foreign.ReservedMinutes);
        Assert.Equal(state is ObservationBlockState.Pending ? 0 : Duration, program.ReservedMinutes);
    }

    /// <summary>Builds a series-instance OB (so Miss is valid from Pending) in the given state via valid transitions only.</summary>
    private static (ObservationBlock Ob, ScienceProgram Program) InState(ObservationBlockState state)
    {
        var program = NewProgram(allocated: 600);
        var ob = NewOb(duration: Duration, seriesId: 7);
        switch (state)
        {
            case ObservationBlockState.Pending:
                break;
            case ObservationBlockState.Scheduled:
                ob.Schedule(program);
                break;
            case ObservationBlockState.InProgress:
                ob.Schedule(program);
                ob.Start();
                break;
            case ObservationBlockState.Completed:
                ob.Schedule(program);
                ob.Start();
                ob.Complete(program, At("23:00"));
                break;
            case ObservationBlockState.Withdrawn:
                ob.Withdraw(program);
                break;
            case ObservationBlockState.Cancelled:
                ob.Cancel(program, RootObId);
                break;
            case ObservationBlockState.Abandoned:
                for (var i = 0; i < ObservationBlock.MaxFailures; i++)
                {
                    ob.Schedule(program);
                    ob.Start();
                    ob.Fail(program);
                }
                break;
            case ObservationBlockState.Missed:
                ob.Miss();
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(state), state, null);
        }
        Assert.Equal(state, ob.State);
        return (ob, program);
    }

    private static void Apply(ObservationBlock ob, ScienceProgram program, Action action)
    {
        switch (action)
        {
            case Action.Schedule: ob.Schedule(program); break;
            case Action.Unschedule: ob.Unschedule(program, UnscheduleReason.ManualRemoval); break;
            case Action.Start: ob.Start(); break;
            case Action.Complete: ob.Complete(program, At("23:30")); break;
            case Action.Fail: ob.Fail(program); break;
            case Action.Withdraw: ob.Withdraw(program); break;
            case Action.Cancel: ob.Cancel(program, RootObId); break;
            case Action.Miss: ob.Miss(); break;
            default: throw new ArgumentOutOfRangeException(nameof(action), action, null);
        }
    }
}
