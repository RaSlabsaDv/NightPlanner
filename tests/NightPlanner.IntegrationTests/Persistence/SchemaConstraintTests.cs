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
    // PostgreSQL orders NaN above every number, so "> 0" alone would accept NaN and Infinity.
    [InlineData("max_seeing_arcsec = 'NaN'", "ck_observation_blocks_max_seeing")]
    [InlineData("max_seeing_arcsec = 'Infinity'", "ck_observation_blocks_max_seeing")]
    [InlineData("max_cloud_cover_percent = 'NaN'", "ck_observation_blocks_max_cloud_cover")]
    [InlineData("earliest_start = '2026-03-15T00:00Z'", "ck_observation_blocks_time_constraint")]
    [InlineData("latest_start = '2026-03-15T00:00Z'", "ck_observation_blocks_time_constraint")]
    [InlineData("earliest_start = '2026-03-15T01:00Z', latest_start = '2026-03-15T00:00Z'", "ck_observation_blocks_time_constraint")]
    [InlineData("state = 'Unknown'", "ck_observation_blocks_state_enum")]
    [InlineData("state = 'Completed'", "ck_observation_blocks_completed_at")]
    [InlineData("completed_at = '2026-03-15T00:00Z'", "ck_observation_blocks_completed_at")]
    [InlineData("state = 'Abandoned', failure_count = 2", "ck_observation_blocks_abandoned")]
    [InlineData("failure_count = -1", "ck_observation_blocks_failure_count")]
    [InlineData("failure_count = 3", "ck_observation_blocks_abandoned")]
    [InlineData("state = 'Cancelled'", "ck_observation_blocks_cancellation_reason")]
    [InlineData("cancellation_reason = 'SeriesFailed'", "ck_observation_blocks_cancellation_reason")]
    [InlineData("state = 'Cancelled', cancellation_reason = 'Cascade'", "ck_observation_blocks_cancelled_by")]
    [InlineData("state = 'Cancelled', cancellation_reason = 'SeriesFailed', cancelled_by_ob_id = id", "ck_observation_blocks_cancelled_by")]
    [InlineData("cancelled_by_ob_id = id", "ck_observation_blocks_cancelled_by")]
    // The domain rejects an OB cancelled by itself; the database must too.
    [InlineData("state = 'Cancelled', cancellation_reason = 'Cascade', cancelled_by_ob_id = id", "ck_observation_blocks_cancelled_by_other")]
    [InlineData("last_unschedule_reason = 'Unknown'", "ck_observation_blocks_last_unschedule_reason_enum")]
    [InlineData("state = 'Cancelled', cancellation_reason = 'Unknown'", "ck_observation_blocks_cancellation_reason_enum")]
    public async Task ObservationBlock_InvalidRow_ViolatesCheck(string set, string constraint)
    {
        var seed = await SeedAsync();

        await AssertViolatesAsync(constraint, () => SqlAsync($"UPDATE observation_blocks SET {set} WHERE id = {seed.Ob.Id}"));
    }

    [Theory]
    [InlineData("state = 'Cancelled', cancellation_reason = 'SeriesFailed'")]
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

    [Fact]
    public async Task ObservationBlock_CancelledByAnotherOb_IsAccepted()
    {
        var seed = await SeedAsync();
        var root = await AddObAsync(seed.Program.Id, seed.Target.Id);

        Assert.Equal(1, await SqlAsync(
            $"UPDATE observation_blocks SET state = 'Cancelled', cancellation_reason = 'Cascade', cancelled_by_ob_id = {root} WHERE id = {seed.Ob.Id}"));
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

    [Theory]
    [InlineData("'NaN'", "1", "50", "5")]
    [InlineData("10", "'NaN'", "50", "5")]
    [InlineData("10", "'Infinity'", "50", "5")]
    [InlineData("10", "1", "'NaN'", "5")]
    [InlineData("10", "1", "50", "'NaN'")]
    [InlineData("10", "1", "50", "'Infinity'")]
    public async Task Forecast_NonFiniteValue_ViolatesCheck(string cloud, string seeing, string humidity, string wind)
    {
        var seed = await SeedAsync();

        await AssertViolatesAsync("ck_forecast_intervals_values", () => SqlAsync(
            "INSERT INTO forecast_intervals (site_id, hour_start, cloud_cover_percent, seeing_arcsec, humidity_percent, wind_speed_mps) " +
            $"VALUES ({seed.Site.Id}, '2026-03-14T23:00Z', {cloud}, {seeing}, {humidity}, {wind})"));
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

    /// <summary>
    /// Remaining CHECK constraints, one row each. Placeholders: {site} {night} {telescope} {instrument} {program}
    /// {target} {ob} are replaced with the seeded ids.
    /// </summary>
    [Theory]
    [InlineData("UPDATE instruments SET capabilities = '{}' WHERE id = {instrument}", "ck_instruments_capabilities_not_empty")]
    [InlineData("UPDATE telescopes SET change_over_minutes = -1 WHERE id = {telescope}", "ck_telescopes_change_over_minutes")]
    [InlineData("UPDATE programs SET category = 'D' WHERE id = {program}", "ck_programs_category_enum")]
    [InlineData("INSERT INTO cadence_series (program_id, target_id, state) VALUES ({program}, {target}, 'Paused')",
        "ck_cadence_series_state_enum")]
    [InlineData("INSERT INTO night_plans (night_id, status) VALUES ({night}, 'Archived')", "ck_night_plans_status_enum")]
    [InlineData("INSERT INTO visibility_windows (target_id, night_id, start_at, end_at) " +
        "VALUES ({target}, {night}, '2026-03-15T00:00Z', '2026-03-15T00:00Z')", "ck_visibility_windows_end_at_after_start_at")]
    [InlineData("WITH p AS (INSERT INTO night_plans (night_id, status) VALUES ({night}, 'Draft') RETURNING id) " +
        "INSERT INTO assignments (plan_id, ob_id, telescope_id, instrument_id, start_at, end_at) " +
        "SELECT id, {ob}, {telescope}, {instrument}, '2026-03-15T00:30Z', '2026-03-15T00:00Z' FROM p",
        "ck_assignments_end_at_after_start_at")]
    public async Task Constraint_InvalidRow_ViolatesCheck(string sqlTemplate, string constraint)
    {
        var seed = await SeedAsync();
        var sql = sqlTemplate
            .Replace("{site}", Id(seed.Site.Id)).Replace("{night}", Id(seed.Night.Id))
            .Replace("{telescope}", Id(seed.Telescope.Id)).Replace("{instrument}", Id(seed.Instrument.Id))
            .Replace("{program}", Id(seed.Program.Id)).Replace("{target}", Id(seed.Target.Id))
            .Replace("{ob}", Id(seed.Ob.Id));

        await AssertViolatesAsync(constraint, () => SqlAsync(sql));
    }

    /// <summary>Natural keys: inserting a copy of a seeded row's key violates its unique index.</summary>
    [Theory]
    [InlineData("INSERT INTO sites (name, time_zone_id) VALUES ('Site-1', 'UTC')", "ix_sites_name")]
    [InlineData("INSERT INTO targets (name) VALUES ('Target-1')", "ix_targets_name")]
    [InlineData("INSERT INTO instruments (name, capabilities) VALUES ('IMG-1', '{imaging}')", "ix_instruments_name")]
    [InlineData("INSERT INTO programs (code, pi_user_id, category, allocated_minutes, used_minutes, reserved_minutes) " +
        "VALUES ('P-1', 1, 'A', 0, 0, 0)", "ix_programs_code")]
    [InlineData("INSERT INTO telescopes (site_id, name, change_over_minutes) VALUES ({site}, 'T1', 0)", "ix_telescopes_site_id_name")]
    [InlineData("INSERT INTO nights (site_id, night_date, start_at, end_at) " +
        "VALUES ({site}, '2026-03-14', '2026-03-14T22:00Z', '2026-03-15T06:00Z')", "ix_nights_site_id_night_date")]
    public async Task NaturalKey_Duplicate_ViolatesUniqueIndex(string sqlTemplate, string index)
    {
        var seed = await SeedAsync("1");

        await AssertViolatesAsync(index, () => SqlAsync(sqlTemplate.Replace("{site}", Id(seed.Site.Id))));
    }

    /// <summary>
    /// PostgreSQL timestamps and dates accept ±infinity; Npgsql maps them to DateTime/DateOnly Min/MaxValue, sentinels
    /// the domain rejects, so the database must reject them too.
    /// </summary>
    [Theory]
    [InlineData("UPDATE nights SET night_date = 'infinity' WHERE id = {night}", "ck_nights_times_finite")]
    // An infinite night bound already breaks the 24-hour limit, which is checked first (constraints run in name order).
    [InlineData("UPDATE nights SET start_at = '-infinity' WHERE id = {night}", "ck_nights_max_24h")]
    [InlineData("INSERT INTO visibility_windows (target_id, night_id, start_at, end_at) " +
        "VALUES ({target}, {night}, '-infinity', '2027-01-05T00:00Z')", "ck_visibility_windows_times_finite")]
    [InlineData("INSERT INTO visibility_windows (target_id, night_id, start_at, end_at) " +
        "VALUES ({target}, {night}, '2027-01-05T00:00Z', 'infinity')", "ck_visibility_windows_times_finite")]
    [InlineData("UPDATE observation_blocks SET submitted_at = 'infinity' WHERE id = {ob}", "ck_observation_blocks_times_finite")]
    [InlineData("UPDATE observation_blocks SET earliest_start = '-infinity', latest_start = '2027-01-05T00:00Z' WHERE id = {ob}",
        "ck_observation_blocks_times_finite")]
    [InlineData("UPDATE observation_blocks SET earliest_start = '2027-01-05T00:00Z', latest_start = 'infinity' WHERE id = {ob}",
        "ck_observation_blocks_times_finite")]
    [InlineData("UPDATE observation_blocks SET state = 'Completed', completed_at = 'infinity' WHERE id = {ob}",
        "ck_observation_blocks_times_finite")]
    [InlineData("INSERT INTO forecast_intervals (site_id, hour_start, cloud_cover_percent, seeing_arcsec, humidity_percent, wind_speed_mps) " +
        "VALUES ({site}, 'infinity', 10, 1, 50, 5)", "ck_forecast_intervals_times_finite")]
    [InlineData("WITH p AS (INSERT INTO night_plans (night_id, status) VALUES ({night}, 'Draft') RETURNING id) " +
        "INSERT INTO assignments (plan_id, ob_id, telescope_id, instrument_id, start_at, end_at) " +
        "SELECT id, {ob}, {telescope}, {instrument}, '-infinity', '2027-01-05T00:00Z' FROM p", "ck_assignments_times_finite")]
    public async Task Timestamp_Infinite_ViolatesCheck(string sqlTemplate, string constraint) =>
        await Constraint_InvalidRow_ViolatesCheck(sqlTemplate, constraint);

    [Fact]
    public async Task Dependency_NegativeLag_ViolatesCheck()
    {
        var seed = await SeedAsync();
        var other = await AddObAsync(seed.Program.Id, seed.Target.Id);

        await AssertViolatesAsync("ck_dependencies_lag", () => SqlAsync(
            "INSERT INTO dependencies (predecessor_id, successor_id, program_id, lag_minutes) " +
            $"VALUES ({seed.Ob.Id}, {other}, {seed.Program.Id}, -1)"));
    }

    [Fact]
    public async Task Dependency_PredecessorFromOtherProgram_ViolatesCompositeForeignKey()
    {
        var first = await SeedAsync("1");
        var second = await SeedAsync("2");

        await AssertViolatesAsync("fk_dependencies_observation_blocks_predecessor_id_program_id", () => SqlAsync(
            "INSERT INTO dependencies (predecessor_id, successor_id, program_id, lag_minutes) " +
            $"VALUES ({second.Ob.Id}, {first.Ob.Id}, {first.Program.Id}, 0)"));
    }

    [Fact]
    public async Task Assignment_SameObTwiceInPlan_ViolatesUniqueIndex()
    {
        var seed = await SeedAsync();
        await using var db = NewContext();
        var plan = new NightPlan(seed.Night.Id);
        plan.AddAssignment(seed.Ob.Id, seed.Telescope.Id, seed.Instrument.Id, TimeInterval.FromStart(NightStart, 30));
        plan.AddAssignment(seed.Ob.Id, seed.Telescope.Id, seed.Instrument.Id, TimeInterval.FromStart(NightStart.AddHours(2), 30));
        db.Add(plan);

        await AssertViolatesAsync("ix_assignments_plan_id_ob_id", () => db.SaveChangesAsync(Ct));
    }

    private static string Id(long id) => id.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private async Task<long> AddObAsync(long programId, long targetId)
    {
        await using var db = NewContext();
        var ob = new NightPlanner.Domain.Observations.ObservationBlock(programId, targetId, 30, [], 50, 1, null, NightStart);
        db.Add(ob);
        await db.SaveChangesAsync(Ct);
        return ob.Id;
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
    private Task<int> SqlAsync(string sql) => ExecuteSqlAsync(sql);
}
