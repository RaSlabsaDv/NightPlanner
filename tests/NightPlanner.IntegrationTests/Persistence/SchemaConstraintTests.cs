using Microsoft.EntityFrameworkCore;
using NightPlanner.Domain.Common;
using NightPlanner.Domain.Planning;
using NightPlanner.Domain.Sites;
using NightPlanner.IntegrationTests.Infrastructure;

namespace NightPlanner.IntegrationTests.Persistence;

/// <summary>The database enforces integrity on its own: raw SQL bypassing the domain is still rejected.</summary>
public sealed class SchemaConstraintTests(PostgresFixture postgres) : DatabaseTest(postgres)
{
    [Fact]
    public async Task PublishedPlan_SecondForSameNight_ViolatesPartialUniqueIndex()
    {
        var seed = await SeedAsync();
        await using var db = NewContext();
        var published = new NightPlan(seed.Night.Id);
        published.Publish();
        db.AddRange(published, new NightPlan(seed.Night.Id), new NightPlan(seed.Night.Id)); // drafts are unlimited
        await db.SaveChangesAsync(Ct);

        var second = new NightPlan(seed.Night.Id);
        second.Publish();
        db.Add(second);

        await AssertViolatesAsync("ux_night_plans_one_published_per_night", () => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Installation_SameInstrumentSameDateOnAnotherSite_ViolatesUniqueIndex()
    {
        var seed = await SeedAsync();
        await using var db = NewContext();
        var otherSite = new Site("Site-2", "Europe/Madrid");
        db.Add(otherSite);
        await db.SaveChangesAsync(Ct);
        var otherNight = new Night(otherSite.Id, NightDate,
            new TimeInterval(NightStart.AddHours(-3), NightEnd.AddHours(-3)));
        var otherTelescope = new Telescope(otherSite.Id, "T9", 10);
        db.AddRange(otherNight, otherTelescope);
        db.Attach(seed.Instrument);
        await db.SaveChangesAsync(Ct);
        seed.Instrument.AddCompatibleTelescope(otherTelescope.Id);
        db.Add(new InstrumentInstallation(seed.Night, seed.Telescope, seed.Instrument));
        await db.SaveChangesAsync(Ct);

        db.Add(new InstrumentInstallation(otherNight, otherTelescope, seed.Instrument));

        await AssertViolatesAsync("ix_instrument_installations_instrument_id_night_date", () => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task Installation_IncompatibleInstrument_ViolatesCompatibilityForeignKey()
    {
        var seed = await SeedAsync();
        var otherTelescope = await AddTelescopeAsync(seed.Site.Id);

        await AssertViolatesAsync("fk_instrument_installations_instrument_compatibilities", () => SqlAsync(
            $"INSERT INTO instrument_installations (night_id, night_date, telescope_id, instrument_id) " +
            $"VALUES ({seed.Night.Id}, '2026-03-14', {otherTelescope}, {seed.Instrument.Id})"));
    }

    [Fact]
    public async Task Installation_NightDateNotMatchingNight_ViolatesForeignKey()
    {
        var seed = await SeedAsync();

        await AssertViolatesAsync("fk_instrument_installations_nights_night_id_night_date", () => SqlAsync(
            $"INSERT INTO instrument_installations (night_id, night_date, telescope_id, instrument_id) " +
            $"VALUES ({seed.Night.Id}, '2026-03-15', {seed.Telescope.Id}, {seed.Instrument.Id})"));
    }

    [Fact]
    public async Task Dependency_AcrossPrograms_ViolatesCompositeForeignKey()
    {
        var first = await SeedAsync("1");
        var second = await SeedAsync("2");

        await AssertViolatesAsync("fk_dependencies_observation_blocks_successor_id_program_id", () => SqlAsync(
            $"INSERT INTO dependencies (predecessor_id, successor_id, program_id, lag_minutes) " +
            $"VALUES ({first.Ob.Id}, {second.Ob.Id}, {first.Program.Id}, 0)"));
    }

    [Fact]
    public async Task Dependency_OnItself_ViolatesCheck()
    {
        var seed = await SeedAsync();

        await AssertViolatesAsync("ck_dependencies_not_self", () => SqlAsync(
            $"INSERT INTO dependencies (predecessor_id, successor_id, program_id, lag_minutes) " +
            $"VALUES ({seed.Ob.Id}, {seed.Ob.Id}, {seed.Program.Id}, 0)"));
    }

    [Theory]
    [InlineData("reserved_minutes = 1, used_minutes = 600", "ck_programs_quota")]
    [InlineData("reserved_minutes = -1", "ck_programs_minutes_non_negative")]
    public async Task Program_QuotaOutOfBounds_ViolatesCheck(string set, string constraint)
    {
        var seed = await SeedAsync();

        await AssertViolatesAsync(constraint, () => SqlAsync($"UPDATE programs SET {set} WHERE id = {seed.Program.Id}"));
    }

    [Theory]
    [InlineData("duration_minutes = 4", "ck_observation_blocks_duration")]
    [InlineData("duration_minutes = 481", "ck_observation_blocks_duration")]
    [InlineData("max_cloud_cover_percent = 100.5", "ck_observation_blocks_max_cloud_cover")]
    [InlineData("max_seeing_arcsec = 0", "ck_observation_blocks_max_seeing")]
    [InlineData("earliest_start = '2026-03-15T00:00Z'", "ck_observation_blocks_time_constraint")]
    [InlineData("latest_start = '2026-03-15T00:00Z'", "ck_observation_blocks_time_constraint")]
    [InlineData("earliest_start = '2026-03-15T01:00Z', latest_start = '2026-03-15T00:00Z'", "ck_observation_blocks_time_constraint")]
    [InlineData("state = 'Unknown'", "ck_observation_blocks_state_enum")]
    [InlineData("state = 'Completed'", "ck_observation_blocks_completed_at")]
    [InlineData("completed_at = '2026-03-15T00:00Z'", "ck_observation_blocks_completed_at")]
    [InlineData("state = 'Abandoned', failure_count = 2", "ck_observation_blocks_abandoned")]
    [InlineData("failure_count = 3", "ck_observation_blocks_abandoned")]
    [InlineData("state = 'Cancelled'", "ck_observation_blocks_cancellation_reason")]
    [InlineData("cancellation_reason = 'SeriesFailed'", "ck_observation_blocks_cancellation_reason")]
    [InlineData("state = 'Cancelled', cancellation_reason = 'Cascade'", "ck_observation_blocks_cancelled_by")]
    [InlineData("state = 'Cancelled', cancellation_reason = 'SeriesFailed', cancelled_by_ob_id = id", "ck_observation_blocks_cancelled_by")]
    [InlineData("cancelled_by_ob_id = id", "ck_observation_blocks_cancelled_by")]
    [InlineData("last_unschedule_reason = 'Unknown'", "ck_observation_blocks_last_unschedule_reason_enum")]
    [InlineData("state = 'Cancelled', cancellation_reason = 'Unknown'", "ck_observation_blocks_cancellation_reason_enum")]
    public async Task ObservationBlock_InvalidRow_ViolatesCheck(string set, string constraint)
    {
        var seed = await SeedAsync();

        await AssertViolatesAsync(constraint, () => SqlAsync($"UPDATE observation_blocks SET {set} WHERE id = {seed.Ob.Id}"));
    }

    [Theory]
    [InlineData("state = 'Cancelled', cancellation_reason = 'SeriesFailed'")]
    [InlineData("state = 'Cancelled', cancellation_reason = 'Cascade', cancelled_by_ob_id = id")]
    [InlineData("state = 'Abandoned', failure_count = 3")]
    [InlineData("state = 'Completed', completed_at = '2026-03-15T00:00Z'")]
    [InlineData("earliest_start = '2026-03-15T00:00Z', latest_start = '2026-03-15T00:00Z'")]
    [InlineData("duration_minutes = 5")]
    [InlineData("duration_minutes = 480")]
    public async Task ObservationBlock_ValidRow_IsAccepted(string set)
    {
        var seed = await SeedAsync();

        Assert.Equal(1, await SqlAsync($"UPDATE observation_blocks SET {set} WHERE id = {seed.Ob.Id}"));
    }

    [Theory]
    [InlineData("'2026-03-14T23:30Z'", "ck_forecast_intervals_whole_hour")]
    [InlineData("'2026-03-14T23:00:30Z'", "ck_forecast_intervals_whole_hour")]
    public async Task Forecast_NotOnWholeHour_ViolatesCheck(string hourStart, string constraint)
    {
        var seed = await SeedAsync();

        await AssertViolatesAsync(constraint, () => SqlAsync(
            "INSERT INTO forecast_intervals (site_id, hour_start, cloud_cover_percent, seeing_arcsec, humidity_percent, wind_speed_mps) " +
            $"VALUES ({seed.Site.Id}, {hourStart}, 10, 1, 50, 5)"));
    }

    [Fact]
    public async Task Forecast_SameSiteAndHour_ViolatesUniqueIndex()
    {
        var seed = await SeedAsync();
        const string insert =
            "INSERT INTO forecast_intervals (site_id, hour_start, cloud_cover_percent, seeing_arcsec, humidity_percent, wind_speed_mps) " +
            "VALUES ({0}, '2026-03-14T23:00Z', 10, 1, 50, 5)";
        await SqlAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, insert, seed.Site.Id));

        await AssertViolatesAsync("ix_forecast_intervals_site_id_hour_start",
            () => SqlAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, insert, seed.Site.Id)));
    }

    [Fact]
    public async Task Interval_EndNotAfterStart_ViolatesCheck()
    {
        var seed = await SeedAsync();

        await AssertViolatesAsync("ck_nights_end_at_after_start_at", () => SqlAsync(
            $"UPDATE nights SET end_at = start_at WHERE id = {seed.Night.Id}"));
    }

    [Fact]
    public async Task Night_LongerThan24Hours_ViolatesCheck()
    {
        var seed = await SeedAsync();

        await AssertViolatesAsync("ck_nights_max_24h", () => SqlAsync(
            $"UPDATE nights SET end_at = start_at + interval '25 hours' WHERE id = {seed.Night.Id}"));
    }

    private async Task<long> AddTelescopeAsync(long siteId)
    {
        await using var db = NewContext();
        var telescope = new Telescope(siteId, "T2", 0);
        db.Add(telescope);
        await db.SaveChangesAsync(Ct);
        return telescope.Id;
    }

    /// <summary>Raw SQL on purpose: bypasses the domain to prove the database rejects the row by itself.</summary>
    private async Task<int> SqlAsync(string sql)
    {
        await using var db = NewContext();
        return await db.Database.ExecuteSqlRawAsync(sql, Ct);
    }
}
