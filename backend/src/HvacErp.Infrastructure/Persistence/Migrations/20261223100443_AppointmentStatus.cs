using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// <c>appointments.status</c> (§14): how far an appointment has come, since when, and why it was not done.
    /// Every row there is starts as planned, and so does what the previous release goes on writing, by the default.
    /// </summary>
    public partial class AppointmentStatus : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "appointments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Planned");

            migrationBuilder.AddColumn<DateTime>(
                name: "status_at",
                table: "appointments",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status_reason",
                table: "appointments",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_appointments_status",
                table: "appointments",
                sql: "status IN ('Planned', 'EnRoute', 'InProgress', 'Done', 'NotDone') AND (status = 'NotDone') = (status_reason IS NOT NULL)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_appointments_status",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "status",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "status_at",
                table: "appointments");

            migrationBuilder.DropColumn(
                name: "status_reason",
                table: "appointments");
        }
    }
}
