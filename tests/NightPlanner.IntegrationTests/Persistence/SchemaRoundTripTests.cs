using Microsoft.EntityFrameworkCore;
using NightPlanner.Domain.Common;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Planning;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Targets;
using NightPlanner.Domain.Weather;
using NightPlanner.IntegrationTests.Infrastructure;

namespace NightPlanner.IntegrationTests.Persistence;

public sealed class SchemaRoundTripTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    [Fact]
    public async Task Model_MatchesLatestMigration()
    {
        await using var db = NewContext();

        Assert.False(db.Database.HasPendingModelChanges(), "Model changed without a migration: run `dotnet ef migrations add`.");
    }

    [Fact]
    public async Task SaveAndLoad_DomainGraph_RoundTripsAllValues()
    {
        var seed = await SeedAsync();
        var constraint = new TimeConstraint(NightStart.AddHours(1), NightStart.AddHours(2));
        long successorId, planId;

        await using (var db = NewContext())
        {
            db.Attach(seed.Program);
            db.Attach(seed.Ob);
            seed.Ob.Schedule(seed.Program);

            var successor = new ObservationBlock(seed.Program.Id, seed.Target.Id, 45, ["spectroscopy", "slit:1.0"],
                30, 0.8, constraint, NightStart.AddDays(-1));
            db.Add(successor);
            await db.SaveChangesAsync(Ct);
            successorId = successor.Id;

            db.AddRange(
                new Dependency(seed.Ob, successor, lagMinutes: 20),
                new InstrumentInstallation(seed.Night, seed.Telescope, seed.Instrument),
                new VisibilityWindow(seed.Target.Id, seed.Night.Id, new TimeInterval(NightStart.AddHours(-1), NightStart.AddHours(3))),
                new ForecastInterval(seed.Site.Id, NightStart, 12.5, 0.9, 85, 15));
            var plan = new NightPlan(seed.Night.Id);
            plan.AddAssignment(seed.Ob.Id, seed.Telescope.Id, seed.Instrument.Id,
                TimeInterval.FromStart(NightStart.AddMinutes(30), 30));
            db.Add(plan);
            await db.SaveChangesAsync(Ct);
            planId = plan.Id;
        }

        await using var read = NewContext();
        var night = await read.Nights.SingleAsync(n => n.Id == seed.Night.Id, Ct);
        Assert.Equal((NightDate, NightStart, NightEnd), (night.NightDate, night.Interval.Start, night.Interval.End));
        Assert.Equal(DateTimeKind.Utc, night.Interval.Start.Kind);

        var instrument = await read.Instruments.Include(i => i.Compatibilities).SingleAsync(Ct);
        Assert.Equal(["filter:R", "imaging"], instrument.Capabilities);
        Assert.True(instrument.IsCompatibleWith(seed.Telescope.Id));

        var program = await read.Programs.SingleAsync(Ct);
        Assert.Equal((600, 0, 30), (program.AllocatedMinutes, program.UsedMinutes, program.ReservedMinutes));

        var first = await read.ObservationBlocks.SingleAsync(o => o.Id == seed.Ob.Id, Ct);
        Assert.Equal((ObservationBlockState.Scheduled, (TimeConstraint?)null), (first.State, first.TimeConstraint));

        var successorRead = await read.ObservationBlocks.SingleAsync(o => o.Id == successorId, Ct);
        Assert.Equal(["slit:1.0", "spectroscopy"], successorRead.RequiredCapabilities);
        Assert.Equal(constraint, successorRead.TimeConstraint);

        var dependency = await read.Dependencies.SingleAsync(Ct);
        Assert.Equal((seed.Program.Id, seed.Ob.Id, successorId, 20),
            (dependency.ProgramId, dependency.PredecessorId, dependency.SuccessorId, dependency.LagMinutes));

        var installation = await read.InstrumentInstallations.SingleAsync(Ct);
        Assert.Equal(NightDate, installation.NightDate);

        var forecast = await read.ForecastIntervals.SingleAsync(Ct);
        Assert.Equal((12.5, 0.9, false), (forecast.CloudCoverPercent, forecast.SeeingArcsec, forecast.IsSiteClosed));

        var window = await read.VisibilityWindows.SingleAsync(Ct);
        Assert.True(window.Interval.Start < night.Interval.Start); // stored as given, not clipped

        var planRead = await read.NightPlans.Include(p => p.Assignments).SingleAsync(p => p.Id == planId, Ct);
        var assignment = Assert.Single(planRead.Assignments);
        Assert.Equal((seed.Ob.Id, 30), (assignment.ObId, assignment.Interval.DurationMinutes));
    }

    [Fact]
    public async Task Cancel_Cascade_PersistsReasonAndRoot()
    {
        var seed = await SeedAsync();
        await using (var db = NewContext())
        {
            var dependent = new ObservationBlock(seed.Program.Id, seed.Target.Id, 30, [], 50, 1, null, NightStart);
            db.Add(dependent);
            await db.SaveChangesAsync(Ct);
            dependent.Cancel(seed.Program, seed.Ob.Id);
            await db.SaveChangesAsync(Ct);
        }

        await using var read = NewContext();
        var cancelled = await read.ObservationBlocks.SingleAsync(o => o.State == ObservationBlockState.Cancelled, Ct);
        Assert.Equal((CancellationReason.Cascade, seed.Ob.Id), (cancelled.CancellationReason, cancelled.CancelledByObId));
    }

    [Fact]
    public async Task Publish_ConcurrentUpdateOfSamePlan_ThrowsConcurrencyException()
    {
        var seed = await SeedAsync();
        long planId;
        await using (var db = NewContext())
        {
            var plan = new NightPlan(seed.Night.Id);
            db.Add(plan);
            await db.SaveChangesAsync(Ct);
            planId = plan.Id;
        }

        await using var first = NewContext();
        await using var second = NewContext();
        var a = await first.NightPlans.SingleAsync(p => p.Id == planId, Ct);
        var b = await second.NightPlans.SingleAsync(p => p.Id == planId, Ct);

        a.Publish();
        await first.SaveChangesAsync(Ct);
        b.Publish();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync(Ct));
    }
}
