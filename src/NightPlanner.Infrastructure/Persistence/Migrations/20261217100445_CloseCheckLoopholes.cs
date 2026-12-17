using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NightPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class CloseCheckLoopholes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddCheckConstraint(
                name: "ck_visibility_windows_times_finite",
                table: "visibility_windows",
                sql: "isfinite(start_at) AND isfinite(end_at)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_observation_blocks_cancelled_by_other",
                table: "observation_blocks",
                sql: "cancelled_by_ob_id <> id");

            migrationBuilder.AddCheckConstraint(
                name: "ck_observation_blocks_times_finite",
                table: "observation_blocks",
                sql: "isfinite(submitted_at) AND isfinite(completed_at) AND isfinite(earliest_start) AND isfinite(latest_start)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_nights_times_finite",
                table: "nights",
                sql: "isfinite(night_date) AND isfinite(start_at) AND isfinite(end_at)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_forecast_intervals_times_finite",
                table: "forecast_intervals",
                sql: "isfinite(hour_start)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_assignments_times_finite",
                table: "assignments",
                sql: "isfinite(start_at) AND isfinite(end_at)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_visibility_windows_times_finite",
                table: "visibility_windows");

            migrationBuilder.DropCheckConstraint(
                name: "ck_observation_blocks_cancelled_by_other",
                table: "observation_blocks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_observation_blocks_times_finite",
                table: "observation_blocks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_nights_times_finite",
                table: "nights");

            migrationBuilder.DropCheckConstraint(
                name: "ck_forecast_intervals_times_finite",
                table: "forecast_intervals");

            migrationBuilder.DropCheckConstraint(
                name: "ck_assignments_times_finite",
                table: "assignments");
        }
    }
}
