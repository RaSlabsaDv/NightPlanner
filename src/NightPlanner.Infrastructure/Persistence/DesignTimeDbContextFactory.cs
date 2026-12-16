using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace NightPlanner.Infrastructure.Persistence;

/// <summary>Used only by <c>dotnet ef</c>. Adding a migration does not connect to the database.</summary>
internal sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<NightPlannerDbContext>
{
    public NightPlannerDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__NightPlanner")
            ?? "Host=localhost;Database=nightplanner;Username=nightplanner";
        var builder = new DbContextOptionsBuilder<NightPlannerDbContext>();
        NightPlannerDbContext.Configure(builder, connectionString);
        return new NightPlannerDbContext(builder.Options);
    }
}
