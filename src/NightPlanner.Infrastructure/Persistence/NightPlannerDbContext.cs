using Microsoft.EntityFrameworkCore;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Planning;
using NightPlanner.Domain.Programs;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Targets;
using NightPlanner.Domain.Weather;

namespace NightPlanner.Infrastructure.Persistence;

public sealed class NightPlannerDbContext(DbContextOptions<NightPlannerDbContext> options) : DbContext(options)
{
    public DbSet<Site> Sites => Set<Site>();
    public DbSet<Night> Nights => Set<Night>();
    public DbSet<Telescope> Telescopes => Set<Telescope>();
    public DbSet<Instrument> Instruments => Set<Instrument>();
    public DbSet<InstrumentInstallation> InstrumentInstallations => Set<InstrumentInstallation>();
    public DbSet<ScienceProgram> Programs => Set<ScienceProgram>();
    public DbSet<Target> Targets => Set<Target>();
    public DbSet<VisibilityWindow> VisibilityWindows => Set<VisibilityWindow>();
    public DbSet<CadenceSeries> CadenceSeries => Set<CadenceSeries>();
    public DbSet<ObservationBlock> ObservationBlocks => Set<ObservationBlock>();
    public DbSet<Dependency> Dependencies => Set<Dependency>();
    public DbSet<ForecastInterval> ForecastIntervals => Set<ForecastInterval>();
    public DbSet<NightPlan> NightPlans => Set<NightPlan>();
    public DbSet<Assignment> Assignments => Set<Assignment>();

    /// <summary>Single place for provider options, shared by DI and the design-time factory.</summary>
    public static void Configure(DbContextOptionsBuilder builder, string connectionString) =>
        builder
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__ef_migrations_history"))
            .UseSnakeCaseNamingConvention();

    protected override void OnModelCreating(ModelBuilder modelBuilder) =>
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NightPlannerDbContext).Assembly);
}
