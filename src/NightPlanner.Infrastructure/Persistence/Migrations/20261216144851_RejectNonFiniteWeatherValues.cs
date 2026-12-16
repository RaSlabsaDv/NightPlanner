using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace NightPlanner.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class RejectNonFiniteWeatherValues : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_observation_blocks_max_seeing",
                table: "observation_blocks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_forecast_intervals_values",
                table: "forecast_intervals");

            migrationBuilder.AddCheckConstraint(
                name: "ck_observation_blocks_max_seeing",
                table: "observation_blocks",
                sql: "max_seeing_arcsec > 0 AND max_seeing_arcsec < 'Infinity'");

            migrationBuilder.AddCheckConstraint(
                name: "ck_forecast_intervals_values",
                table: "forecast_intervals",
                sql: "cloud_cover_percent BETWEEN 0 AND 100 AND humidity_percent BETWEEN 0 AND 100 AND seeing_arcsec >= 0 AND seeing_arcsec < 'Infinity' AND wind_speed_mps >= 0 AND wind_speed_mps < 'Infinity'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_observation_blocks_max_seeing",
                table: "observation_blocks");

            migrationBuilder.DropCheckConstraint(
                name: "ck_forecast_intervals_values",
                table: "forecast_intervals");

            migrationBuilder.AddCheckConstraint(
                name: "ck_observation_blocks_max_seeing",
                table: "observation_blocks",
                sql: "max_seeing_arcsec > 0");

            migrationBuilder.AddCheckConstraint(
                name: "ck_forecast_intervals_values",
                table: "forecast_intervals",
                sql: "cloud_cover_percent BETWEEN 0 AND 100 AND seeing_arcsec >= 0 AND humidity_percent BETWEEN 0 AND 100 AND wind_speed_mps >= 0");
        }
    }
}
