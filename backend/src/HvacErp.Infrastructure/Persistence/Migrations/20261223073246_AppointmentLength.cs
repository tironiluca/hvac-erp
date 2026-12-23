using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// <c>appointments.half_days</c> (§14): how long an appointment lasts when it goes on past its first time band.
    /// Null for every row there is, and for what the previous release goes on writing: that time band only.
    /// The type rule also admits <c>Block</c>, which no release writes yet, so the one that does needs no migration.
    /// </summary>
    public partial class AppointmentLength : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_appointments_type",
                table: "appointments");

            migrationBuilder.AddColumn<int>(
                name: "half_days",
                table: "appointments",
                type: "integer",
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_appointments_half_days",
                table: "appointments",
                sql: "half_days IS NULL OR (slot IS NOT NULL AND half_days BETWEEN 2 AND 28)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_appointments_type",
                table: "appointments",
                sql: "(type = 'Installation' AND quote_id IS NOT NULL AND repair_id IS NULL AND slot IS NOT NULL) OR (type = 'Repair' AND repair_id IS NOT NULL AND quote_id IS NULL) OR (type = 'Block' AND quote_id IS NULL AND repair_id IS NULL AND slot IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_appointments_half_days",
                table: "appointments");

            migrationBuilder.DropCheckConstraint(
                name: "ck_appointments_type",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "half_days",
                table: "appointments");

            migrationBuilder.AddCheckConstraint(
                name: "ck_appointments_type",
                table: "appointments",
                sql: "(type = 'Installation' AND quote_id IS NOT NULL AND repair_id IS NULL AND slot IS NOT NULL) OR (type = 'Repair' AND repair_id IS NOT NULL AND quote_id IS NULL)");
        }
    }
}
