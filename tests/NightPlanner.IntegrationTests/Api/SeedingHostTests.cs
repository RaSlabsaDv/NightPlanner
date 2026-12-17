using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using NightPlanner.Api.Hosting;
using NightPlanner.Infrastructure.Seeding;
using NightPlanner.IntegrationTests.Infrastructure;
using NightPlanner.IntegrationTests.Seeding;

namespace NightPlanner.IntegrationTests.Api;

public sealed class SeedingHostTests(PostgresFixture postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Parse_NoOptions_UsesDefaults()
    {
        var options = SeedCommand.Parse([]);

        Assert.Equal(new SeedParameters(SeedScale.Small, 42, new DateOnly(2027, 1, 4)), options.Parameters);
        Assert.Equal((false, (string?)null), (options.Reset, options.ManifestPath));
    }

    [Fact]
    public void Parse_AllOptions_AreRead()
    {
        var options = SeedCommand.Parse(["--scale", "MEDIUM", "--seed", "7", "--start", "2027-02-01", "--reset", "--manifest", "m.json"]);

        Assert.Equal(new SeedParameters(SeedScale.Medium, 7, new DateOnly(2027, 2, 1)), options.Parameters);
        Assert.Equal((true, "m.json"), (options.Reset, options.ManifestPath));
    }

    [Theory]
    [InlineData("--scale", "large")]
    [InlineData("--seed", "x")]
    [InlineData("--start", "04.01.2027")]
    [InlineData("--seed")]
    [InlineData("--verbose")]
    public void Parse_InvalidArguments_Throw(params string[] args) =>
        Assert.Throws<FormatException>(() => SeedCommand.Parse(args));

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("small:42", "small:42 from 2027-01-04")]
    [InlineData("Medium:7:2027-02-01", "medium:7 from 2027-02-01")]
    public void StartupSeeding_Read_ParsesSetting(string? value, string? expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [StartupSeeding.Key] = value })
            .Build();

        Assert.Equal(expected, StartupSeeding.Read(configuration)?.ToString());
    }

    [Theory]
    [InlineData("small")]
    [InlineData("big:42")]
    [InlineData("small:x")]
    [InlineData("small:42:tomorrow")]
    public void StartupSeeding_Read_InvalidValue_Throws(string value)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { [StartupSeeding.Key] = value })
            .Build();

        var ex = Assert.Throws<InvalidOperationException>(() => StartupSeeding.Read(configuration));
        Assert.Contains(StartupSeeding.Key, ex.Message);
    }

    [Fact]
    public async Task SeedOnStartup_EmptyDatabase_MigratesAndSeedsSmall()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync(Ct);
        await using var factory = ApiFactory.WithDatabase(connectionString,
            ("Database:MigrateOnStartup", "true"), ("Seed:OnStartup", "small:42"));

        _ = factory.Server;

        await using var db = PostgresFixture.CreateContext(connectionString);
        Assert.Equal((1, 60), (await db.Sites.CountAsync(Ct), await db.ObservationBlocks.CountAsync(Ct)));
    }

    [Fact]
    public async Task SeedOnStartup_NonEmptyDatabase_SkipsAndHostStarts()
    {
        var connectionString = await postgres.CreateDatabaseAsync(Ct);
        await using (var db = PostgresFixture.CreateContext(connectionString))
        {
            db.Add(new NightPlanner.Domain.Sites.Site("Existing", "UTC"));
            await db.SaveChangesAsync(Ct);
        }
        await using var factory = ApiFactory.WithDatabase(connectionString, ("Seed:OnStartup", "small:42"));

        var response = await factory.CreateClient().GetAsync("/health/live", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var check = PostgresFixture.CreateContext(connectionString);
        Assert.Equal(["Existing"], await check.Sites.Select(s => s.Name).ToListAsync(Ct));
    }

    [Fact]
    public async Task SeedCommand_RunsMigrationsSeedsAndRefusesASecondRun()
    {
        var connectionString = await postgres.CreateEmptyDatabaseAsync(Ct);
        await using var factory = ApiFactory.WithDatabase(connectionString);
        var manifestPath = Path.Combine(Path.GetTempPath(), $"np-manifest-{Guid.NewGuid():N}.json");

        try
        {
            Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, ["seed", "--manifest", manifestPath], Ct));
            Assert.Equal(1, await SeedCommand.RunAsync(factory.Services, ["seed"], Ct));
            Assert.Equal(0, await SeedCommand.RunAsync(factory.Services, ["seed", "--seed", "7", "--reset"], Ct));
            Assert.Equal(2, await SeedCommand.RunAsync(factory.Services, ["seed", "--scale", "huge"], Ct));

            using var manifest = JsonDocument.Parse(await File.ReadAllTextAsync(manifestPath, Ct));
            Assert.Equal("Small", manifest.RootElement.GetProperty("parameters").GetProperty("scale").GetString());
            Assert.Equal(60, manifest.RootElement.GetProperty("counts").GetProperty("observation_blocks").GetInt32());
        }
        finally
        {
            File.Delete(manifestPath);
        }

        await using var db = PostgresFixture.CreateContext(connectionString);
        var expected = GeneratedData.Get(SeedScale.Small, seed: 7);
        Assert.Equal(expected.Sites[0].Name, (await db.Sites.SingleAsync(Ct)).Name);
        Assert.Equal(expected.ObservationBlocks.Count, await db.ObservationBlocks.CountAsync(Ct));
    }

    [Fact]
    public async Task SeedCommand_DatabaseUnreachable_ReturnsExitCode1()
    {
        // Documented contract: 0 success, 1 failure, 2 invalid arguments — not an unhandled-exception crash.
        await using var factory = ApiFactory.WithDatabase(ApiFactory.UnreachableConnectionString);

        Assert.Equal(1, await SeedCommand.RunAsync(factory.Services, ["seed"], Ct));
    }

    [Fact]
    public async Task DevSeed_Development_SeedsThenConflictsThenResets()
    {
        await using var factory = ApiFactory.WithDatabase(await postgres.CreateDatabaseAsync(Ct));
        var client = factory.CreateClient();

        var first = await client.PostAsync("/api/dev/seed?seed=42", null, Ct);
        var second = await client.PostAsync("/api/dev/seed?seed=42", null, Ct);
        var reset = await client.PostAsync("/api/dev/seed?seed=7&reset=true", null, Ct);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        using var body = JsonDocument.Parse(await first.Content.ReadAsStringAsync(Ct));
        Assert.Equal(60, body.RootElement.GetProperty("counts").GetProperty("observation_blocks").GetInt32());
        Assert.Equal("Small", body.RootElement.GetProperty("parameters").GetProperty("scale").GetString());
        var expectedReasons = body.RootElement.GetProperty("manifest").GetProperty("unplaceableObs").EnumerateArray()
            .Select(u => u.GetProperty("expectedReason").ValueKind == JsonValueKind.Null ? null : u.GetProperty("expectedReason").GetString())
            .ToHashSet();
        Assert.Equal(new HashSet<string?> { "NOT_VISIBLE", "WEATHER", "TIME_CONSTRAINT", null }, expectedReasons);

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var problem = await second.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal("database_not_empty", problem.GetProperty("code").GetString());
        Assert.Equal("application/problem+json", second.Content.Headers.ContentType?.MediaType);

        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
    }

    [Fact]
    public async Task DevSeed_Production_IsNotMapped()
    {
        await using var factory = new ApiFactory(
            new Dictionary<string, string?> { ["ConnectionStrings:Default"] = ApiFactory.UnreachableConnectionString },
            environment: "Production");

        var response = await factory.CreateClient().PostAsync("/api/dev/seed", null, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
