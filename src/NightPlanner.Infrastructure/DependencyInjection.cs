using Microsoft.Extensions.DependencyInjection;
using NightPlanner.Infrastructure.Persistence;
using NightPlanner.Infrastructure.Seeding;

namespace NightPlanner.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers infrastructure services. The connection string is resolved lazily (per DbContext options build),
    /// so hosts and tests can supply it through any configuration source.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, Func<IServiceProvider, string> connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        services.AddDbContext<NightPlannerDbContext>((sp, options) =>
            NightPlannerDbContext.Configure(options, connectionString(sp)));
        services.AddScoped<DatabaseSeeder>();
        return services;
    }
}
