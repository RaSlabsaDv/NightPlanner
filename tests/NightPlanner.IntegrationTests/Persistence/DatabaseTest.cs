using Microsoft.EntityFrameworkCore;
using NightPlanner.Domain.Common;
using NightPlanner.Domain.Observations;
using NightPlanner.Domain.Programs;
using NightPlanner.Domain.Sites;
using NightPlanner.Domain.Targets;
using NightPlanner.Infrastructure.Persistence;
using NightPlanner.IntegrationTests.Infrastructure;
using Npgsql;

namespace NightPlanner.IntegrationTests.Persistence;

/// <summary>Base for tests that need their own migrated database.</summary>
public abstract class DatabaseTest(PostgresFixture postgres) : IAsyncLifetime
{
    protected static readonly DateOnly NightDate = new(2026, 3, 14);
    protected static readonly DateTime NightStart = new(2026, 3, 14, 23, 0, 0, DateTimeKind.Utc);
    protected static readonly DateTime NightEnd = new(2026, 3, 15, 7, 0, 0, DateTimeKind.Utc); // crosses UTC midnight

    private string _connectionString = null!;

    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    protected PostgresFixture Postgres => postgres;

    public async ValueTask InitializeAsync() => _connectionString = await postgres.CreateDatabaseAsync(Ct);

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    protected NightPlannerDbContext NewContext() => PostgresFixture.CreateContext(_connectionString);

    /// <summary>
    /// Executes SQL verbatim through Npgsql — no EF, no placeholder formatting (EF's raw-SQL APIs treat "{…}" as
    /// parameters, which breaks literals such as the empty array '{}').
    /// </summary>
    protected async Task<int> ExecuteSqlAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteNonQueryAsync(Ct);
    }

    /// <summary>Minimal valid graph: site, night across midnight, telescope, compatible instrument, program, target, Pending OB.</summary>
    protected async Task<Seed> SeedAsync(string suffix = "1")
    {
        await using var db = NewContext();
        var site = new Site($"Site-{suffix}", "America/Santiago");
        var target = new Target($"Target-{suffix}");
        var program = new ScienceProgram($"P-{suffix}", piUserId: 1, ProgramCategory.A, allocatedMinutes: 600);
        db.AddRange(site, target, program);
        await db.SaveChangesAsync(Ct);

        var night = new Night(site.Id, NightDate, new TimeInterval(NightStart, NightEnd));
        var telescope = new Telescope(site.Id, "T1", changeOverMinutes: 15);
        db.AddRange(night, telescope);
        await db.SaveChangesAsync(Ct);

        var instrument = new Instrument($"IMG-{suffix}", ["imaging", "filter:R"]);
        instrument.AddCompatibleTelescope(telescope.Id);
        var ob = new ObservationBlock(program.Id, target.Id, 30, ["imaging"], 50, 1.5, null, NightStart.AddDays(-5));
        db.AddRange(instrument, ob);
        await db.SaveChangesAsync(Ct);

        return new Seed(site, night, telescope, instrument, program, target, ob);
    }

    /// <summary>Runs <paramref name="act"/> and asserts PostgreSQL rejected it with the given constraint.</summary>
    protected static async Task<PostgresException> AssertViolatesAsync(string constraint, Func<Task> act)
    {
        var thrown = await Record.ExceptionAsync(act);
        var postgres = thrown as PostgresException ?? (thrown as DbUpdateException)?.InnerException as PostgresException;
        Assert.True(postgres is not null, $"Expected a PostgreSQL error for {constraint}, got: {thrown}");
        Assert.Equal(constraint, postgres.ConstraintName);
        return postgres;
    }

    protected sealed record Seed(
        Site Site,
        Night Night,
        Telescope Telescope,
        Instrument Instrument,
        ScienceProgram Program,
        Target Target,
        ObservationBlock Ob);
}
