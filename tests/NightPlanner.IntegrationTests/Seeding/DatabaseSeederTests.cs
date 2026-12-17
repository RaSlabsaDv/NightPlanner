using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Targets;
using NightPlanner.Infrastructure.Persistence;
using NightPlanner.Infrastructure.Seeding;
using NightPlanner.IntegrationTests.Infrastructure;
using NightPlanner.IntegrationTests.Persistence;
using Npgsql;

namespace NightPlanner.IntegrationTests.Seeding;

public sealed class DatabaseSeederTests(PostgresFixture fixture) : DatabaseTest(fixture)
{
    private static readonly SeedParameters Small42 = GeneratedData.Parameters(SeedScale.Small);

    [Fact]
    public async Task Seed_Small_ReloadedThroughEfMatchesGeneratedDataExactly()
    {
        await SeedAsync(Small42);

        var reloaded = await LoadAsync(GeneratedData.Get(SeedScale.Small).Manifest);

        Assert.Equal(CanonicalDump.Lines(GeneratedData.Get(SeedScale.Small)), CanonicalDump.Lines(reloaded));
    }

    [Fact]
    public async Task Seed_ExplicitIds_IdentitySequencesContinueAfterThem()
    {
        await SeedAsync(Small42);
        var data = GeneratedData.Get(SeedScale.Small);

        await using var db = NewContext();
        var site = new Site("Added later", "UTC");
        var ob = new ObservationBlock(data.Programs[0].Id, data.Targets[0].Id, 30, ["imaging"], 50, 1.5, null, NightStart);
        db.AddRange(site, ob);
        await db.SaveChangesAsync(Ct);

        Assert.Equal((data.Sites.Count + 1L, data.ObservationBlocks.Count + 1L), (site.Id, ob.Id));
    }

    [Fact]
    public async Task Seed_NonEmptyDatabase_IsRefusedAndKeepsData()
    {
        await SeedAsync(Small42);

        await Assert.ThrowsAsync<DatabaseNotEmptyException>(() => SeedAsync(Small42 with { Seed = 7 }));

        Assert.Equal(CanonicalDump.Hash(GeneratedData.Get(SeedScale.Small)), CanonicalDump.Hash(await LoadAsync(GeneratedData.Get(SeedScale.Small).Manifest)));
    }

    [Fact]
    public async Task Seed_Reset_ReplacesDataWithTheNewDataset()
    {
        await SeedAsync(Small42);

        await SeedAsync(Small42 with { Seed = 7 }, reset: true);

        var expected = GeneratedData.Get(SeedScale.Small, seed: 7);
        Assert.Equal(CanonicalDump.Hash(expected), CanonicalDump.Hash(await LoadAsync(expected.Manifest)));
    }

    [Fact]
    public async Task Seed_Reset_AlsoClearsTablesTheGeneratorDoesNotWrite()
    {
        await SeedAsync(Small42);
        var data = GeneratedData.Get(SeedScale.Small);
        await using (var db = NewContext())
        {
            var plan = new NightPlanner.Domain.Planning.NightPlan(data.Nights[0].Id);
            plan.AddAssignment(data.ObservationBlocks[0].Id, data.Telescopes[0].Id, data.Instruments[0].Id,
                NightPlanner.Domain.Common.TimeInterval.FromStart(data.Nights[0].Interval.Start, 30));
            db.Add(plan);
            await db.SaveChangesAsync(Ct);
        }

        await SeedAsync(Small42, reset: true);

        await using var check = NewContext();
        Assert.False(await check.NightPlans.AnyAsync(Ct));
        Assert.False(await check.Assignments.AnyAsync(Ct));
        Assert.Equal(CanonicalDump.Hash(data), CanonicalDump.Hash(await LoadAsync(data.Manifest)));
    }

    [Fact]
    public async Task SeedIfEmpty_NonEmptyDatabase_SkipsWithoutError()
    {
        await SeedAsync(Small42);

        await using var db = NewContext();
        var result = await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedIfEmptyAsync(Small42 with { Seed = 7 }, Ct);

        Assert.Null(result);
        Assert.Equal(CanonicalDump.Hash(GeneratedData.Get(SeedScale.Small)), CanonicalDump.Hash(await LoadAsync(GeneratedData.Get(SeedScale.Small).Manifest)));
    }

    [Fact]
    public async Task SeedIfEmpty_TwoConcurrentSeeders_ExactlyOneSeedsAndDataIsIntact()
    {
        await using var first = NewContext();
        await using var second = NewContext();

        var results = await Task.WhenAll(
            new DatabaseSeeder(first, NullLogger<DatabaseSeeder>.Instance).SeedIfEmptyAsync(Small42, Ct),
            new DatabaseSeeder(second, NullLogger<DatabaseSeeder>.Instance).SeedIfEmptyAsync(Small42 with { Seed = 7 }, Ct));

        var winner = Assert.Single(results, r => r is not null)!;
        var expected = GeneratedData.Get(SeedScale.Small, winner.Parameters.Seed);
        Assert.Equal(CanonicalDump.Hash(expected), CanonicalDump.Hash(await LoadAsync(expected.Manifest)));
    }

    [Fact]
    public async Task Seed_TwoConcurrentSeeders_TheLoserIsRefused()
    {
        await using var first = NewContext();
        await using var second = NewContext();

        var outcomes = await Task.WhenAll(
            Record.ExceptionAsync(() => new DatabaseSeeder(first, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small42, reset: false, Ct)).AsTask(),
            Record.ExceptionAsync(() => new DatabaseSeeder(second, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small42, reset: false, Ct)).AsTask());

        Assert.Single(outcomes, o => o is null);
        Assert.IsType<DatabaseNotEmptyException>(Assert.Single(outcomes, o => o is not null));
    }

    [Fact]
    public async Task Seed_SameParametersInTwoDatabases_GivesIdenticalTableDumps()
    {
        await SeedAsync(Small42);
        var other = await Postgres.CreateDatabaseAsync(Ct);
        await using (var db = PostgresFixture.CreateContext(other))
            await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(Small42, reset: false, Ct);

        await using var first = NewContext();
        await using var second = PostgresFixture.CreateContext(other);
        Assert.Equal(await DumpTablesAsync(first), await DumpTablesAsync(second));
    }

    [Fact]
    public async Task Seed_ForeignKeysAfterSeeding_AreExactlyTheMigratedOnes()
    {
        var before = await ForeignKeysAsync();

        await SeedAsync(Small42);

        Assert.NotEmpty(before);
        Assert.Equal(before, await ForeignKeysAsync());
    }

    [Fact]
    public async Task Seed_EveryForeignKeyOfTheEfModel_ExistsAfterSeeding()
    {
        await SeedAsync(Small42, reset: true);

        await using var db = NewContext();
        var model = db.Model.GetEntityTypes()
            .SelectMany(e => e.GetForeignKeys())
            .Select(fk => $"{fk.DeclaringEntityType.GetTableName()}.{fk.GetConstraintName()}")
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
        var database = (await ForeignKeysAsync()).Select(fk => fk[..fk.IndexOf(':', StringComparison.Ordinal)]).ToList();

        Assert.NotEmpty(model);
        Assert.Equal(model, database);
    }

    [Fact]
    public async Task Write_DanglingReference_FailsOnTheForeignKeyAndLeavesNothing()
    {
        var foreignKeysBefore = await ForeignKeysAsync();
        var valid = GeneratedData.Get(SeedScale.Small);
        var broken = CopyWith(valid, windows: [new VisibilityWindow(valid.Targets[0].Id, nightId: 9_999, valid.VisibilityWindows[0].Interval, id: 1)]);

        await using (var db = NewContext())
        {
            await using var transaction = await db.Database.BeginTransactionAsync(Ct);
            var ex = await Record.ExceptionAsync(() => SeedWriter.WriteAsync(db, broken, NullLogger.Instance, Ct));
            Assert.Equal("fk_visibility_windows_nights_night_id", Assert.IsType<PostgresException>(ex).ConstraintName);
        }

        await using var check = NewContext();
        Assert.False(await check.Sites.AnyAsync(Ct));
        Assert.Equal(foreignKeysBefore, await ForeignKeysAsync()); // the dropped FKs came back with the rollback
    }

    [Fact]
    [Trait("Category", "Slow")]
    public async Task Seed_Medium_IsCompleteAndWithinTimeBudget()
    {
        var started = Stopwatch.GetTimestamp();
        var result = await SeedAsync(GeneratedData.Parameters(SeedScale.Medium));
        var elapsed = Stopwatch.GetElapsedTime(started);
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"medium: generation {result.GenerationMs} ms, write {result.WriteMs} ms, total {elapsed.TotalMilliseconds:F0} ms");

        // Target on a laptop: generation ≤ 1 s, write ≤ 5 s; the bound leaves room for CI runners.
        Assert.True(elapsed < TimeSpan.FromSeconds(30), $"Seeding medium took {elapsed}.");
        var expected = GeneratedData.Get(SeedScale.Medium);
        Assert.Equal(CanonicalDump.Hash(expected), CanonicalDump.Hash(await LoadAsync(expected.Manifest)));
    }

    private async Task<List<string>> ForeignKeysAsync()
    {
        await using var db = NewContext();
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(
            "SELECT conrelid::regclass::text || '.' || conname || ': ' || pg_get_constraintdef(oid) " +
            "FROM pg_constraint WHERE contype = 'f' AND connamespace = 'public'::regnamespace ORDER BY 1", connection);
        var result = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Ct);
        while (await reader.ReadAsync(Ct))
            result.Add(reader.GetString(0));
        return result;
    }

    private static SeedData CopyWith(SeedData data, IReadOnlyList<VisibilityWindow> windows) => new()
    {
        Sites = data.Sites,
        Telescopes = data.Telescopes,
        Nights = data.Nights,
        Instruments = data.Instruments,
        Installations = data.Installations,
        Programs = data.Programs,
        Targets = data.Targets,
        VisibilityWindows = windows,
        CadenceSeries = data.CadenceSeries,
        ObservationBlocks = data.ObservationBlocks,
        Dependencies = data.Dependencies,
        Forecasts = data.Forecasts,
        Manifest = data.Manifest,
    };

    private async Task<SeedResult> SeedAsync(SeedParameters parameters, bool reset = false)
    {
        await using var db = NewContext();
        return await new DatabaseSeeder(db, NullLogger<DatabaseSeeder>.Instance).SeedAsync(parameters, reset, Ct);
    }

    private async Task<SeedData> LoadAsync(SeedManifest manifest)
    {
        await using var db = NewContext();
        return new SeedData
        {
            Sites = await db.Sites.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            Telescopes = await db.Telescopes.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            Nights = await db.Nights.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            Instruments = await db.Instruments.AsNoTracking().Include(i => i.Compatibilities).OrderBy(x => x.Id).ToListAsync(Ct),
            Installations = await db.InstrumentInstallations.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            Programs = await db.Programs.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            Targets = await db.Targets.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            VisibilityWindows = await db.VisibilityWindows.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            CadenceSeries = await db.CadenceSeries.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            ObservationBlocks = await db.ObservationBlocks.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            Dependencies = await db.Dependencies.AsNoTracking().OrderBy(x => x.PredecessorId).ThenBy(x => x.SuccessorId).ToListAsync(Ct),
            Forecasts = await db.ForecastIntervals.AsNoTracking().OrderBy(x => x.Id).ToListAsync(Ct),
            Manifest = manifest,
        };
    }

    /// <summary>SHA-256 per table of PostgreSQL's own text dump, rows ordered by every column.</summary>
    private static async Task<List<string>> DumpTablesAsync(NightPlannerDbContext db)
    {
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await connection.OpenAsync(Ct);
        var hashes = new List<string>();
        foreach (var table in SeedWriter.AllTables(db.Model))
        {
            var columnCount = EntityTableMap.For(db.Model, db.Model.GetEntityTypes().First(e => e.GetTableName() == table).ClrType).Columns.Count;
            var orderBy = string.Join(", ", Enumerable.Range(1, columnCount));
            using var reader = await connection.BeginTextExportAsync($"COPY (SELECT * FROM \"{table}\" ORDER BY {orderBy}) TO STDOUT", Ct);
            var text = await reader.ReadToEndAsync(Ct);
            hashes.Add($"{table}:{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))}");
        }
        return hashes;
    }
}
