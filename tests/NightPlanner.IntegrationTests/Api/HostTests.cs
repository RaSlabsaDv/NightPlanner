using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Time.Testing;
using NightPlanner.Api.Features.ServiceInfo;
using NightPlanner.IntegrationTests.Infrastructure;
using Npgsql;

namespace NightPlanner.IntegrationTests.Api;

public sealed class HostTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Live_DatabaseUnreachable_Returns200()
    {
        await using var factory = ApiFactory.WithDatabase(ApiFactory.UnreachableConnectionString);

        var response = await factory.CreateClient().GetAsync("/health/live", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_DatabaseReachable_Returns200()
    {
        await using var factory = ApiFactory.WithDatabase(await postgres.CreateDatabaseAsync(Ct));

        var response = await factory.CreateClient().GetAsync("/health/ready", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Ready_DatabaseUnreachable_Returns503()
    {
        await using var factory = ApiFactory.WithDatabase(ApiFactory.UnreachableConnectionString);

        var response = await factory.CreateClient().GetAsync("/health/ready", Ct);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    [Fact]
    public async Task Ready_DatabaseNeverResponds_Returns503WithinCheckTimeout()
    {
        // Black hole: the OS completes the TCP handshake into the backlog, nothing ever answers. Npgsql's own
        // timeout (60 s) is far above the 3 s check timeout, so only the health-check timeout can end the probe.
        var blackHole = new TcpListener(IPAddress.Loopback, 0);
        blackHole.Start();
        try
        {
            var port = ((IPEndPoint)blackHole.LocalEndpoint).Port;
            await using var factory = ApiFactory.WithDatabase(
                $"Host=127.0.0.1;Port={port};Database=none;Username=none;Password=none;Timeout=60;Pooling=false");
            var client = factory.CreateClient();

            var started = Stopwatch.GetTimestamp();
            var response = await client.GetAsync("/health/ready", Ct);
            var elapsed = Stopwatch.GetElapsedTime(started);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.InRange(elapsed, TimeSpan.FromSeconds(2.9), TimeSpan.FromSeconds(15));
        }
        finally
        {
            blackHole.Stop();
        }
    }

    [Fact]
    public async Task OpenApi_Development_ReturnsValidDocumentWithEndpoints()
    {
        await using var factory = ApiFactory.WithDatabase(ApiFactory.UnreachableConnectionString);

        var response = await factory.CreateClient().GetAsync("/openapi/v1.json", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        var root = document.RootElement;
        Assert.StartsWith("3.", root.GetProperty("openapi").GetString());
        Assert.False(string.IsNullOrEmpty(root.GetProperty("info").GetProperty("title").GetString()));
        Assert.False(string.IsNullOrEmpty(root.GetProperty("info").GetProperty("version").GetString()));
        Assert.True(root.GetProperty("paths").TryGetProperty("/api/info", out var info));
        Assert.Equal("GetServiceInfo", info.GetProperty("get").GetProperty("operationId").GetString());
    }

    [Fact]
    public async Task SwaggerUi_Development_IsServed()
    {
        await using var factory = ApiFactory.WithDatabase(ApiFactory.UnreachableConnectionString);

        var response = await factory.CreateClient().GetAsync("/swagger/index.html", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(null, HttpStatusCode.NotFound)]
    [InlineData("", HttpStatusCode.NotFound)]
    [InlineData("false", HttpStatusCode.NotFound)]
    [InlineData("true", HttpStatusCode.OK)]
    [InlineData("TRUE", HttpStatusCode.OK)]
    public async Task OpenApi_Production_ServedOnlyWhenEnabled(string? enabled, HttpStatusCode expected)
    {
        var settings = new Dictionary<string, string?> { ["ConnectionStrings:Default"] = ApiFactory.UnreachableConnectionString };
        if (enabled is not null)
            settings["OpenApi:Enabled"] = enabled;
        await using var factory = new ApiFactory(settings, environment: "Production");
        var client = factory.CreateClient();

        Assert.Equal(expected, (await client.GetAsync("/openapi/v1.json", Ct)).StatusCode);
        Assert.Equal(expected, (await client.GetAsync("/swagger/index.html", Ct)).StatusCode);
    }

    [Fact]
    public async Task MigrateOnStartup_Enabled_AppliesAllMigrationsToEmptyDatabase()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync(Ct);
        await using var factory = ApiFactory.WithDatabase(connectionString, ("Database:MigrateOnStartup", "true"));

        _ = factory.Server; // builds and starts the host

        await using var db = PostgresFixture.CreateContext(connectionString);
        Assert.Empty(await db.Database.GetPendingMigrationsAsync(Ct));
        Assert.Equal(db.Database.GetMigrations(), await db.Database.GetAppliedMigrationsAsync(Ct));
    }

    [Fact]
    public async Task MigrateOnStartup_NotSet_LeavesDatabaseEmpty()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync(Ct);
        await using var factory = ApiFactory.WithDatabase(connectionString);

        _ = factory.Server;

        await using var db = PostgresFixture.CreateContext(connectionString);
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync(Ct));
    }

    [Fact]
    public async Task MigrateOnStartup_EmptyValue_TreatedAsNotSet()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync(Ct);
        await using var factory = ApiFactory.WithDatabase(connectionString, ("Database:MigrateOnStartup", ""));

        _ = factory.Server;

        await using var db = PostgresFixture.CreateContext(connectionString);
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync(Ct));
    }

    [Theory]
    [InlineData("Database:MigrateOnStartup")]
    [InlineData("OpenApi:Enabled")] // evaluated even in Development, where it would not change anything
    public async Task Flag_NonEmptyInvalidValue_HostFailsToStart(string key)
    {
        await using var factory = ApiFactory.WithDatabase(ApiFactory.UnreachableConnectionString, (key, "yes"));

        var ex = Assert.ThrowsAny<Exception>(() => factory.Server);

        Assert.Contains(Flatten(ex), e => e is InvalidOperationException && e.Message.Contains(key));
    }

    [Fact]
    public async Task MigrateOnStartup_DatabaseUnreachable_HostFailsToStart()
    {
        await using var factory = ApiFactory.WithDatabase(
            ApiFactory.UnreachableConnectionString, ("Database:MigrateOnStartup", "true"));

        var ex = Assert.ThrowsAny<Exception>(() => factory.Server);

        Assert.Contains(Flatten(ex), e => e is NpgsqlException);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Startup_MissingConnectionString_HostFailsToStart(string? connectionString)
    {
        var settings = new Dictionary<string, string?>();
        if (connectionString is not null)
            settings["ConnectionStrings:Default"] = connectionString;
        await using var factory = new ApiFactory(settings);

        var ex = Assert.ThrowsAny<Exception>(() => factory.Server);

        Assert.Contains(Flatten(ex), e => e is InvalidOperationException && e.Message.Contains("ConnectionStrings__Default"));
    }

    [Fact]
    public async Task Info_UsesRegisteredTimeProvider()
    {
        var now = new DateTimeOffset(2026, 3, 14, 23, 30, 0, TimeSpan.Zero);
        await using var factory = new ApiFactory(
            new Dictionary<string, string?> { ["ConnectionStrings:Default"] = ApiFactory.UnreachableConnectionString },
            configureServices: services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(new FakeTimeProvider(now))));

        var info = await factory.CreateClient().GetFromJsonAsync<ServiceInfoResponse>("/api/info", Ct);

        Assert.NotNull(info);
        Assert.Equal(("NightPlanner", now), (info.Name, info.ServerTimeUtc));
    }

    private static IEnumerable<Exception> Flatten(Exception ex)
    {
        for (Exception? current = ex; current is not null; current = current.InnerException)
        {
            yield return current;
            if (current is AggregateException aggregate)
            {
                foreach (var inner in aggregate.InnerExceptions.SelectMany(Flatten))
                    yield return inner;
            }
        }
    }
}
