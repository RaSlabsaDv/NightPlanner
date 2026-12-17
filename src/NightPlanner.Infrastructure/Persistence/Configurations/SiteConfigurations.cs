using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using NightPlanner.Domain.Sites;

namespace NightPlanner.Infrastructure.Persistence.Configurations;

internal sealed class SiteConfiguration : IEntityTypeConfiguration<Site>
{
    public void Configure(EntityTypeBuilder<Site> builder)
    {
        builder.ToTable("sites");
        builder.Property(s => s.Id).UseIdentityByDefaultColumn();
        builder.HasIndex(s => s.Name).IsUnique();
    }
}

internal sealed class NightConfiguration : IEntityTypeConfiguration<Night>
{
    public void Configure(EntityTypeBuilder<Night> builder)
    {
        builder.ToTable("nights", t =>
            t.HasCheckConstraint("ck_nights_max_24h", "end_at - start_at <= interval '24 hours'"));
        builder.Property(n => n.Id).UseIdentityByDefaultColumn();
        builder.HasInterval(n => n.Interval, "nights");
        builder.HasFiniteTimes("nights", "night_date", "start_at", "end_at");
        builder.HasOne<Site>().WithMany().HasForeignKey(n => n.SiteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(n => new { n.SiteId, n.NightDate }).IsUnique();
        // Target of the composite FK from instrument_installations (keeps the denormalized night_date consistent).
        builder.HasAlternateKey(n => new { n.Id, n.NightDate });
    }
}

internal sealed class TelescopeConfiguration : IEntityTypeConfiguration<Telescope>
{
    public void Configure(EntityTypeBuilder<Telescope> builder)
    {
        builder.ToTable("telescopes", t =>
            t.HasCheckConstraint("ck_telescopes_change_over_minutes", "change_over_minutes >= 0"));
        builder.Property(t => t.Id).UseIdentityByDefaultColumn();
        builder.HasOne<Site>().WithMany().HasForeignKey(t => t.SiteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(t => new { t.SiteId, t.Name }).IsUnique();
    }
}

internal sealed class InstrumentConfiguration : IEntityTypeConfiguration<Instrument>
{
    public void Configure(EntityTypeBuilder<Instrument> builder)
    {
        builder.ToTable("instruments", t =>
            t.HasCheckConstraint("ck_instruments_capabilities_not_empty", "cardinality(capabilities) >= 1"));
        builder.Property(i => i.Id).UseIdentityByDefaultColumn();
        builder.HasIndex(i => i.Name).IsUnique();
        builder.Ignore(i => i.Capabilities);
        builder.Property<string[]>("_capabilities").HasColumnName("capabilities").IsRequired();
        builder.HasMany(i => i.Compatibilities).WithOne()
            .HasForeignKey(c => c.InstrumentId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(i => i.Compatibilities).HasField("_compatibilities");
    }
}

internal sealed class InstrumentCompatibilityConfiguration : IEntityTypeConfiguration<InstrumentCompatibility>
{
    public void Configure(EntityTypeBuilder<InstrumentCompatibility> builder)
    {
        builder.ToTable("instrument_compatibilities");
        builder.HasKey(c => new { c.InstrumentId, c.TelescopeId });
        builder.HasOne<Telescope>().WithMany().HasForeignKey(c => c.TelescopeId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class InstrumentInstallationConfiguration : IEntityTypeConfiguration<InstrumentInstallation>
{
    public void Configure(EntityTypeBuilder<InstrumentInstallation> builder)
    {
        builder.ToTable("instrument_installations");
        builder.Property(i => i.Id).UseIdentityByDefaultColumn();

        // (night_id, night_date) must match the night: the copied date cannot drift.
        builder.HasOne<Night>().WithMany()
            .HasForeignKey(i => new { i.NightId, i.NightDate })
            .HasPrincipalKey(n => new { n.Id, n.NightDate })
            .OnDelete(DeleteBehavior.Restrict);

        // Only compatible (instrument, telescope) pairs can be installed.
        builder.HasOne<InstrumentCompatibility>().WithMany()
            .HasForeignKey(i => new { i.InstrumentId, i.TelescopeId })
            .HasConstraintName("fk_instrument_installations_instrument_compatibilities")
            .OnDelete(DeleteBehavior.Restrict);

        // I11: an instrument is on at most one telescope per night date, across all sites.
        builder.HasIndex(i => new { i.InstrumentId, i.NightDate }).IsUnique();
        builder.HasIndex(i => new { i.NightId, i.TelescopeId });
    }
}
