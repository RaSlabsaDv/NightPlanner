using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NightPlanner.Domain.Programs;
using NightPlanner.Domain.Targets;
using NightPlanner.Domain.Sites;

namespace NightPlanner.Infrastructure.Persistence.Configurations;

internal sealed class ScienceProgramConfiguration : IEntityTypeConfiguration<ScienceProgram>
{
    public void Configure(EntityTypeBuilder<ScienceProgram> builder)
    {
        builder.ToTable("programs", t =>
        {
            t.HasCheckConstraint("ck_programs_minutes_non_negative",
                "allocated_minutes >= 0 AND used_minutes >= 0 AND reserved_minutes >= 0");
            // I9 as a hard DB invariant: no ordering of concurrent operations can overspend a quota.
            t.HasCheckConstraint("ck_programs_quota", "used_minutes + reserved_minutes <= allocated_minutes");
        });
        builder.Property(p => p.Id).UseIdentityByDefaultColumn();
        builder.HasIndex(p => p.Code).IsUnique();
        builder.Property(p => p.Category).HasConversion<string>();
        builder.HasEnumCheck<ScienceProgram, ProgramCategory>("programs", "category");
        // pi_user_id: FK to users is added with authentication (day 2).
    }
}

internal sealed class TargetConfiguration : IEntityTypeConfiguration<Target>
{
    public void Configure(EntityTypeBuilder<Target> builder)
    {
        builder.ToTable("targets");
        builder.Property(t => t.Id).UseIdentityByDefaultColumn();
        builder.HasIndex(t => t.Name).IsUnique();
    }
}

internal sealed class VisibilityWindowConfiguration : IEntityTypeConfiguration<VisibilityWindow>
{
    public void Configure(EntityTypeBuilder<VisibilityWindow> builder)
    {
        builder.ToTable("visibility_windows");
        builder.Property(w => w.Id).UseIdentityByDefaultColumn();
        builder.HasInterval(w => w.Interval, "visibility_windows");
        builder.HasFiniteTimes("visibility_windows", "start_at", "end_at");
        builder.HasOne<Target>().WithMany().HasForeignKey(w => w.TargetId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Night>().WithMany().HasForeignKey(w => w.NightId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(w => new { w.NightId, w.TargetId });
    }
}
