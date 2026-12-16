using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace NightPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "instruments",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "text", nullable: false),
                    capabilities = table.Column<string[]>(type: "text[]", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_instruments", x => x.id);
                    table.CheckConstraint("ck_instruments_capabilities_not_empty", "cardinality(capabilities) >= 1");
                });

            migrationBuilder.CreateTable(
                name: "programs",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "text", nullable: false),
                    pi_user_id = table.Column<long>(type: "bigint", nullable: false),
                    category = table.Column<string>(type: "text", nullable: false),
                    allocated_minutes = table.Column<int>(type: "integer", nullable: false),
                    used_minutes = table.Column<int>(type: "integer", nullable: false),
                    reserved_minutes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_programs", x => x.id);
                    table.CheckConstraint("ck_programs_category_enum", "category IN ('A', 'B', 'C')");
                    table.CheckConstraint("ck_programs_minutes_non_negative", "allocated_minutes >= 0 AND used_minutes >= 0 AND reserved_minutes >= 0");
                    table.CheckConstraint("ck_programs_quota", "used_minutes + reserved_minutes <= allocated_minutes");
                });

            migrationBuilder.CreateTable(
                name: "sites",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "text", nullable: false),
                    time_zone_id = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_sites", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "targets",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    name = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_targets", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "forecast_intervals",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    site_id = table.Column<long>(type: "bigint", nullable: false),
                    hour_start = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    cloud_cover_percent = table.Column<double>(type: "double precision", nullable: false),
                    seeing_arcsec = table.Column<double>(type: "double precision", nullable: false),
                    humidity_percent = table.Column<double>(type: "double precision", nullable: false),
                    wind_speed_mps = table.Column<double>(type: "double precision", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_forecast_intervals", x => x.id);
                    table.CheckConstraint("ck_forecast_intervals_values", "cloud_cover_percent BETWEEN 0 AND 100 AND seeing_arcsec >= 0 AND humidity_percent BETWEEN 0 AND 100 AND wind_speed_mps >= 0");
                    table.CheckConstraint("ck_forecast_intervals_whole_hour", "extract(epoch FROM hour_start)::bigint % 3600 = 0");
                    table.ForeignKey(
                        name: "fk_forecast_intervals_sites_site_id",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "nights",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    site_id = table.Column<long>(type: "bigint", nullable: false),
                    night_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    start_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_nights", x => x.id);
                    table.UniqueConstraint("ak_nights_id_night_date", x => new { x.id, x.night_date });
                    table.CheckConstraint("ck_nights_end_at_after_start_at", "end_at > start_at");
                    table.CheckConstraint("ck_nights_max_24h", "end_at - start_at <= interval '24 hours'");
                    table.ForeignKey(
                        name: "fk_nights_sites_site_id",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "telescopes",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    site_id = table.Column<long>(type: "bigint", nullable: false),
                    name = table.Column<string>(type: "text", nullable: false),
                    change_over_minutes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_telescopes", x => x.id);
                    table.CheckConstraint("ck_telescopes_change_over_minutes", "change_over_minutes >= 0");
                    table.ForeignKey(
                        name: "fk_telescopes_sites_site_id",
                        column: x => x.site_id,
                        principalTable: "sites",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "cadence_series",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    program_id = table.Column<long>(type: "bigint", nullable: false),
                    target_id = table.Column<long>(type: "bigint", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cadence_series", x => x.id);
                    table.CheckConstraint("ck_cadence_series_state_enum", "state IN ('Active', 'Failed')");
                    table.ForeignKey(
                        name: "fk_cadence_series_programs_program_id",
                        column: x => x.program_id,
                        principalTable: "programs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_cadence_series_targets_target_id",
                        column: x => x.target_id,
                        principalTable: "targets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "night_plans",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    night_id = table.Column<long>(type: "bigint", nullable: false),
                    status = table.Column<string>(type: "text", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_night_plans", x => x.id);
                    table.CheckConstraint("ck_night_plans_status_enum", "status IN ('Draft', 'Published', 'Closed')");
                    table.ForeignKey(
                        name: "fk_night_plans_nights_night_id",
                        column: x => x.night_id,
                        principalTable: "nights",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "visibility_windows",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    target_id = table.Column<long>(type: "bigint", nullable: false),
                    night_id = table.Column<long>(type: "bigint", nullable: false),
                    end_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    start_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_visibility_windows", x => x.id);
                    table.CheckConstraint("ck_visibility_windows_end_at_after_start_at", "end_at > start_at");
                    table.ForeignKey(
                        name: "fk_visibility_windows_nights_night_id",
                        column: x => x.night_id,
                        principalTable: "nights",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_visibility_windows_targets_target_id",
                        column: x => x.target_id,
                        principalTable: "targets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "instrument_compatibilities",
                columns: table => new
                {
                    instrument_id = table.Column<long>(type: "bigint", nullable: false),
                    telescope_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_instrument_compatibilities", x => new { x.instrument_id, x.telescope_id });
                    table.ForeignKey(
                        name: "fk_instrument_compatibilities_instruments_instrument_id",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_instrument_compatibilities_telescopes_telescope_id",
                        column: x => x.telescope_id,
                        principalTable: "telescopes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "observation_blocks",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    program_id = table.Column<long>(type: "bigint", nullable: false),
                    target_id = table.Column<long>(type: "bigint", nullable: false),
                    cadence_series_id = table.Column<long>(type: "bigint", nullable: true),
                    duration_minutes = table.Column<int>(type: "integer", nullable: false),
                    max_cloud_cover_percent = table.Column<double>(type: "double precision", nullable: false),
                    max_seeing_arcsec = table.Column<double>(type: "double precision", nullable: false),
                    submitted_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    state = table.Column<string>(type: "text", nullable: false),
                    failure_count = table.Column<int>(type: "integer", nullable: false),
                    last_unschedule_reason = table.Column<string>(type: "text", nullable: true),
                    completed_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "text", nullable: true),
                    cancelled_by_ob_id = table.Column<long>(type: "bigint", nullable: true),
                    required_capabilities = table.Column<string[]>(type: "text[]", nullable: false),
                    earliest_start = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    latest_start = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_observation_blocks", x => x.id);
                    table.UniqueConstraint("ak_observation_blocks_id_program_id", x => new { x.id, x.program_id });
                    table.CheckConstraint("ck_observation_blocks_abandoned", "(state = 'Abandoned') = (failure_count = 3)");
                    table.CheckConstraint("ck_observation_blocks_cancellation_reason", "(state = 'Cancelled') = (cancellation_reason IS NOT NULL)");
                    table.CheckConstraint("ck_observation_blocks_cancellation_reason_enum", "cancellation_reason IN ('Cascade', 'SeriesFailed')");
                    table.CheckConstraint("ck_observation_blocks_cancelled_by", "(cancellation_reason IS NOT DISTINCT FROM 'Cascade') = (cancelled_by_ob_id IS NOT NULL)");
                    table.CheckConstraint("ck_observation_blocks_completed_at", "(state = 'Completed') = (completed_at IS NOT NULL)");
                    table.CheckConstraint("ck_observation_blocks_duration", "duration_minutes BETWEEN 5 AND 480");
                    table.CheckConstraint("ck_observation_blocks_failure_count", "failure_count BETWEEN 0 AND 3");
                    table.CheckConstraint("ck_observation_blocks_last_unschedule_reason_enum", "last_unschedule_reason IN ('PreemptedByToO', 'Weather', 'Maintenance', 'ManualRemoval')");
                    table.CheckConstraint("ck_observation_blocks_max_cloud_cover", "max_cloud_cover_percent BETWEEN 0 AND 100");
                    table.CheckConstraint("ck_observation_blocks_max_seeing", "max_seeing_arcsec > 0");
                    table.CheckConstraint("ck_observation_blocks_state_enum", "state IN ('Pending', 'Scheduled', 'InProgress', 'Completed', 'Withdrawn', 'Cancelled', 'Abandoned', 'Missed')");
                    table.CheckConstraint("ck_observation_blocks_time_constraint", "(earliest_start IS NULL) = (latest_start IS NULL) AND (earliest_start IS NULL OR latest_start >= earliest_start)");
                    table.ForeignKey(
                        name: "fk_observation_blocks_cadence_series_cadence_series_id",
                        column: x => x.cadence_series_id,
                        principalTable: "cadence_series",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_observation_blocks_observation_blocks_cancelled_by_ob_id",
                        column: x => x.cancelled_by_ob_id,
                        principalTable: "observation_blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_observation_blocks_programs_program_id",
                        column: x => x.program_id,
                        principalTable: "programs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_observation_blocks_targets_target_id",
                        column: x => x.target_id,
                        principalTable: "targets",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "instrument_installations",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    night_id = table.Column<long>(type: "bigint", nullable: false),
                    night_date = table.Column<DateOnly>(type: "date", nullable: false),
                    telescope_id = table.Column<long>(type: "bigint", nullable: false),
                    instrument_id = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_instrument_installations", x => x.id);
                    table.ForeignKey(
                        name: "fk_instrument_installations_instrument_compatibilities",
                        columns: x => new { x.instrument_id, x.telescope_id },
                        principalTable: "instrument_compatibilities",
                        principalColumns: new[] { "instrument_id", "telescope_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_instrument_installations_nights_night_id_night_date",
                        columns: x => new { x.night_id, x.night_date },
                        principalTable: "nights",
                        principalColumns: new[] { "id", "night_date" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "assignments",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    plan_id = table.Column<long>(type: "bigint", nullable: false),
                    ob_id = table.Column<long>(type: "bigint", nullable: false),
                    telescope_id = table.Column<long>(type: "bigint", nullable: false),
                    instrument_id = table.Column<long>(type: "bigint", nullable: false),
                    end_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    start_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_assignments", x => x.id);
                    table.CheckConstraint("ck_assignments_end_at_after_start_at", "end_at > start_at");
                    table.ForeignKey(
                        name: "fk_assignments_instruments_instrument_id",
                        column: x => x.instrument_id,
                        principalTable: "instruments",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assignments_night_plans_plan_id",
                        column: x => x.plan_id,
                        principalTable: "night_plans",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_assignments_observation_blocks_ob_id",
                        column: x => x.ob_id,
                        principalTable: "observation_blocks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_assignments_telescopes_telescope_id",
                        column: x => x.telescope_id,
                        principalTable: "telescopes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "dependencies",
                columns: table => new
                {
                    predecessor_id = table.Column<long>(type: "bigint", nullable: false),
                    successor_id = table.Column<long>(type: "bigint", nullable: false),
                    program_id = table.Column<long>(type: "bigint", nullable: false),
                    lag_minutes = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_dependencies", x => new { x.predecessor_id, x.successor_id });
                    table.CheckConstraint("ck_dependencies_lag", "lag_minutes >= 0");
                    table.CheckConstraint("ck_dependencies_not_self", "predecessor_id <> successor_id");
                    table.ForeignKey(
                        name: "fk_dependencies_observation_blocks_predecessor_id_program_id",
                        columns: x => new { x.predecessor_id, x.program_id },
                        principalTable: "observation_blocks",
                        principalColumns: new[] { "id", "program_id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_dependencies_observation_blocks_successor_id_program_id",
                        columns: x => new { x.successor_id, x.program_id },
                        principalTable: "observation_blocks",
                        principalColumns: new[] { "id", "program_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_assignments_instrument_id",
                table: "assignments",
                column: "instrument_id");

            migrationBuilder.CreateIndex(
                name: "ix_assignments_ob_id",
                table: "assignments",
                column: "ob_id");

            migrationBuilder.CreateIndex(
                name: "ix_assignments_plan_id_ob_id",
                table: "assignments",
                columns: new[] { "plan_id", "ob_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_assignments_telescope_id",
                table: "assignments",
                column: "telescope_id");

            migrationBuilder.CreateIndex(
                name: "ix_cadence_series_program_id",
                table: "cadence_series",
                column: "program_id");

            migrationBuilder.CreateIndex(
                name: "ix_cadence_series_target_id",
                table: "cadence_series",
                column: "target_id");

            migrationBuilder.CreateIndex(
                name: "ix_dependencies_predecessor_id_program_id",
                table: "dependencies",
                columns: new[] { "predecessor_id", "program_id" });

            migrationBuilder.CreateIndex(
                name: "ix_dependencies_successor_id_program_id",
                table: "dependencies",
                columns: new[] { "successor_id", "program_id" });

            migrationBuilder.CreateIndex(
                name: "ix_forecast_intervals_site_id_hour_start",
                table: "forecast_intervals",
                columns: new[] { "site_id", "hour_start" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_instrument_compatibilities_telescope_id",
                table: "instrument_compatibilities",
                column: "telescope_id");

            migrationBuilder.CreateIndex(
                name: "ix_instrument_installations_instrument_id_night_date",
                table: "instrument_installations",
                columns: new[] { "instrument_id", "night_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_instrument_installations_instrument_id_telescope_id",
                table: "instrument_installations",
                columns: new[] { "instrument_id", "telescope_id" });

            migrationBuilder.CreateIndex(
                name: "ix_instrument_installations_night_id_night_date",
                table: "instrument_installations",
                columns: new[] { "night_id", "night_date" });

            migrationBuilder.CreateIndex(
                name: "ix_instrument_installations_night_id_telescope_id",
                table: "instrument_installations",
                columns: new[] { "night_id", "telescope_id" });

            migrationBuilder.CreateIndex(
                name: "ix_instruments_name",
                table: "instruments",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_night_plans_night_id_status",
                table: "night_plans",
                columns: new[] { "night_id", "status" });

            migrationBuilder.CreateIndex(
                name: "ux_night_plans_one_published_per_night",
                table: "night_plans",
                column: "night_id",
                unique: true,
                filter: "status = 'Published'");

            migrationBuilder.CreateIndex(
                name: "ix_nights_site_id_night_date",
                table: "nights",
                columns: new[] { "site_id", "night_date" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_observation_blocks_cadence_series_id",
                table: "observation_blocks",
                column: "cadence_series_id");

            migrationBuilder.CreateIndex(
                name: "ix_observation_blocks_cancelled_by_ob_id",
                table: "observation_blocks",
                column: "cancelled_by_ob_id");

            migrationBuilder.CreateIndex(
                name: "ix_observation_blocks_program_id_state",
                table: "observation_blocks",
                columns: new[] { "program_id", "state" });

            migrationBuilder.CreateIndex(
                name: "ix_observation_blocks_state",
                table: "observation_blocks",
                column: "state");

            migrationBuilder.CreateIndex(
                name: "ix_observation_blocks_target_id",
                table: "observation_blocks",
                column: "target_id");

            migrationBuilder.CreateIndex(
                name: "ix_programs_code",
                table: "programs",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_sites_name",
                table: "sites",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_targets_name",
                table: "targets",
                column: "name",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_telescopes_site_id_name",
                table: "telescopes",
                columns: new[] { "site_id", "name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_visibility_windows_night_id_target_id",
                table: "visibility_windows",
                columns: new[] { "night_id", "target_id" });

            migrationBuilder.CreateIndex(
                name: "ix_visibility_windows_target_id",
                table: "visibility_windows",
                column: "target_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "assignments");

            migrationBuilder.DropTable(
                name: "dependencies");

            migrationBuilder.DropTable(
                name: "forecast_intervals");

            migrationBuilder.DropTable(
                name: "instrument_installations");

            migrationBuilder.DropTable(
                name: "visibility_windows");

            migrationBuilder.DropTable(
                name: "night_plans");

            migrationBuilder.DropTable(
                name: "observation_blocks");

            migrationBuilder.DropTable(
                name: "instrument_compatibilities");

            migrationBuilder.DropTable(
                name: "nights");

            migrationBuilder.DropTable(
                name: "cadence_series");

            migrationBuilder.DropTable(
                name: "instruments");

            migrationBuilder.DropTable(
                name: "telescopes");

            migrationBuilder.DropTable(
                name: "programs");

            migrationBuilder.DropTable(
                name: "targets");

            migrationBuilder.DropTable(
                name: "sites");
        }
    }
}
