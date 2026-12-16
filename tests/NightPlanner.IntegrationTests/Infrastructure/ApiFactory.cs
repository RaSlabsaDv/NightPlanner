using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace NightPlanner.IntegrationTests.Infrastructure;

/// <summary>In-memory API host with per-test settings (connection string, flags) and optional service overrides.</summary>
public sealed class ApiFactory(
    IReadOnlyDictionary<string, string?> settings,
    string environment = "Development",
    Action<IServiceCollection>? configureServices = null) : WebApplicationFactory<Program>
{
    /// <summary>Closed local port: connections are refused immediately, no timeout wait.</summary>
    public const string UnreachableConnectionString =
        "Host=127.0.0.1;Port=1;Database=none;Username=none;Password=none;Timeout=2";

    public static ApiFactory WithDatabase(string connectionString, params (string Key, string? Value)[] extra)
    {
        var all = new Dictionary<string, string?> { ["ConnectionStrings:Default"] = connectionString };
        foreach (var (key, value) in extra)
            all[key] = value;
        return new ApiFactory(all);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        foreach (var (key, value) in settings)
            builder.UseSetting(key, value);
        if (configureServices is not null)
            builder.ConfigureTestServices(configureServices);
    }
}
