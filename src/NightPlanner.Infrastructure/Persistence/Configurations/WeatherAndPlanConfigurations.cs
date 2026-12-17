using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Planning;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Weather;

namespace NightPlanner.Infrastructure.Persistence.Configurations;

internal sealed class ForecastIntervalConfiguration : IEntityTypeConfiguration<ForecastInterval>
{
    public void Configure(EntityTypeBuilder<ForecastInterval> builder)
    {
        builder.ToTable("forecast_intervals", t =>
        {
            // Epoch arithmetic, not date_trunc: independent of the session time zone.
            t.HasCheckConstraint("ck_forecast_intervals_whole_hour", "extract(epoch FROM hour_start)::bigint % 3600 = 0");
            // "< 'Infinity'" also rejects NaN (sorted above every number in PostgreSQL), matching the domain guards.
            t.HasCheckConstraint("ck_forecast_intervals_values",
                "cloud_cover_percent BETWEEN 0 AND 100 AND humidity_percent BETWEEN 0 AND 100 " +
                "AND seeing_arcsec >= 0 AND seeing_arcsec < 'Infinity' " +
                "AND wind_speed_mps >= 0 AND wind_speed_mps < 'Infinity'");
        });
        builder.Property(f => f.Id).UseIdentityByDefaultColumn();
        builder.HasFiniteTimes("forecast_intervals", "hour_start");
        builder.Ignore(f => f.Interval);
        builder.Ignore(f => f.IsSiteClosed);
        builder.HasOne<Site>().WithMany().HasForeignKey(f => f.SiteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(f => new { f.SiteId, f.HourStart }).IsUnique();
    }
}

internal sealed class NightPlanConfiguration : IEntityTypeConfiguration<NightPlan>
{
    public const string VersionProperty = "Version";

    public void Configure(EntityTypeBuilder<NightPlan> builder)
    {
        builder.ToTable("night_plans");
        builder.Property(p => p.Id).UseIdentityByDefaultColumn();
        builder.Property(p => p.Status).HasConversion<string>();
        builder.HasEnumCheck<NightPlan, NightPlanStatus>("night_plans", "status");

        // Optimistic concurrency on PostgreSQL's system column xmin (no extra column).
        builder.Property<uint>(VersionProperty).IsRowVersion();

        builder.HasOne<Night>().WithMany().HasForeignKey(p => p.NightId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(p => p.NightId)
            .IsUnique()
            .HasFilter("status = 'Published'")
            .HasDatabaseName("ux_night_plans_one_published_per_night");
        builder.HasIndex(p => new { p.NightId, p.Status });

        builder.HasMany(p => p.Assignments).WithOne()
            .HasForeignKey(a => a.PlanId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Assignments).HasField("_assignments");
    }
}

internal sealed class AssignmentConfiguration : IEntityTypeConfiguration<Assignment>
{
    public void Configure(EntityTypeBuilder<Assignment> builder)
    {
        builder.ToTable("assignments");
        builder.Property(a => a.Id).UseIdentityByDefaultColumn();
        builder.HasInterval(a => a.Interval, "assignments");
        builder.HasFiniteTimes("assignments", "start_at", "end_at");
        builder.HasOne<ObservationBlock>().WithMany().HasForeignKey(a => a.ObId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Telescope>().WithMany().HasForeignKey(a => a.TelescopeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Instrument>().WithMany().HasForeignKey(a => a.InstrumentId).OnDelete(DeleteBehavior.Restrict);
        // An OB appears at most once per plan; I10 across plans is a placement rule.
        builder.HasIndex(a => new { a.PlanId, a.ObId }).IsUnique();
        builder.HasIndex(a => a.ObId);
    }
}
