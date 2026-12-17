using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Programs;
using NightPlanner.Domain.Targets;

namespace NightPlanner.Infrastructure.Persistence.Configurations;

internal sealed class CadenceSeriesConfiguration : IEntityTypeConfiguration<CadenceSeries>
{
    public void Configure(EntityTypeBuilder<CadenceSeries> builder)
    {
        builder.ToTable("cadence_series");
        builder.Property(s => s.Id).UseIdentityByDefaultColumn();
        builder.Property(s => s.State).HasConversion<string>();
        builder.HasEnumCheck<CadenceSeries, CadenceSeriesState>("cadence_series", "state");
        builder.HasOne<ScienceProgram>().WithMany().HasForeignKey(s => s.ProgramId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Target>().WithMany().HasForeignKey(s => s.TargetId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ObservationBlockConfiguration : IEntityTypeConfiguration<ObservationBlock>
{
    private const string Table = "observation_blocks";

    public void Configure(EntityTypeBuilder<ObservationBlock> builder)
    {
        builder.ToTable(Table, t =>
        {
            t.HasCheckConstraint("ck_observation_blocks_duration",
                $"duration_minutes BETWEEN {ObservationBlock.MinDurationMinutes} AND {ObservationBlock.MaxDurationMinutes}");
            t.HasCheckConstraint("ck_observation_blocks_max_cloud_cover", "max_cloud_cover_percent BETWEEN 0 AND 100");
            // PostgreSQL sorts NaN above every number (and above Infinity): the upper bound rejects both, matching the domain.
            t.HasCheckConstraint("ck_observation_blocks_max_seeing", "max_seeing_arcsec > 0 AND max_seeing_arcsec < 'Infinity'");
            t.HasCheckConstraint("ck_observation_blocks_failure_count",
                $"failure_count BETWEEN 0 AND {ObservationBlock.MaxFailures}");
            t.HasCheckConstraint("ck_observation_blocks_time_constraint",
                "(earliest_start IS NULL) = (latest_start IS NULL) " +
                "AND (earliest_start IS NULL OR latest_start >= earliest_start)");
            t.HasCheckConstraint("ck_observation_blocks_completed_at",
                "(state = 'Completed') = (completed_at IS NOT NULL)");
            t.HasCheckConstraint("ck_observation_blocks_abandoned",
                $"(state = 'Abandoned') = (failure_count = {ObservationBlock.MaxFailures})");
            t.HasCheckConstraint("ck_observation_blocks_cancellation_reason",
                "(state = 'Cancelled') = (cancellation_reason IS NOT NULL)");
            // IS NOT DISTINCT FROM: a NULL reason must count as "not Cascade", not as unknown (CHECK passes on NULL).
            t.HasCheckConstraint("ck_observation_blocks_cancelled_by",
                "(cancellation_reason IS NOT DISTINCT FROM 'Cascade') = (cancelled_by_ob_id IS NOT NULL)");
            // Mirrors the domain: a cascade root is another OB, never the cancelled OB itself.
            t.HasCheckConstraint("ck_observation_blocks_cancelled_by_other", "cancelled_by_ob_id <> id");
        });
        builder.Property(o => o.Id).UseIdentityByDefaultColumn();
        builder.HasFiniteTimes(Table, "submitted_at", "completed_at", "earliest_start", "latest_start");

        builder.Ignore(o => o.RequiredCapabilities);
        builder.Property<string[]>("_requiredCapabilities").HasColumnName("required_capabilities").IsRequired();

        builder.ComplexProperty(o => o.TimeConstraint, c =>
        {
            c.Property(t => t.EarliestStart).HasColumnName("earliest_start");
            c.Property(t => t.LatestStart).HasColumnName("latest_start");
        });

        builder.Property(o => o.State).HasConversion<string>();
        builder.Property(o => o.LastUnscheduleReason).HasConversion<string>();
        builder.Property(o => o.CancellationReason).HasConversion<string>();
        builder.HasEnumCheck<ObservationBlock, ObservationBlockState>(Table, "state");
        builder.HasEnumCheck<ObservationBlock, UnscheduleReason>(Table, "last_unschedule_reason");
        builder.HasEnumCheck<ObservationBlock, CancellationReason>(Table, "cancellation_reason");

        builder.HasOne<ScienceProgram>().WithMany().HasForeignKey(o => o.ProgramId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Target>().WithMany().HasForeignKey(o => o.TargetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CadenceSeries>().WithMany().HasForeignKey(o => o.CadenceSeriesId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ObservationBlock>().WithMany().HasForeignKey(o => o.CancelledByObId).OnDelete(DeleteBehavior.Restrict);

        // Target of the composite FKs from dependencies ("same program" enforced by the DB).
        builder.HasAlternateKey(o => new { o.Id, o.ProgramId });
        builder.HasIndex(o => new { o.ProgramId, o.State });
        builder.HasIndex(o => o.State);
    }
}

internal sealed class DependencyConfiguration : IEntityTypeConfiguration<Dependency>
{
    public void Configure(EntityTypeBuilder<Dependency> builder)
    {
        builder.ToTable("dependencies", t =>
        {
            t.HasCheckConstraint("ck_dependencies_not_self", "predecessor_id <> successor_id");
            t.HasCheckConstraint("ck_dependencies_lag", "lag_minutes >= 0");
        });
        builder.HasKey(d => new { d.PredecessorId, d.SuccessorId });

        builder.HasOne<ObservationBlock>().WithMany()
            .HasForeignKey(d => new { d.PredecessorId, d.ProgramId })
            .HasPrincipalKey(o => new { o.Id, o.ProgramId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ObservationBlock>().WithMany()
            .HasForeignKey(d => new { d.SuccessorId, d.ProgramId })
            .HasPrincipalKey(o => new { o.Id, o.ProgramId })
            .OnDelete(DeleteBehavior.Restrict);
    }
}
