using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The private address of an installer's calendar (§14): the hash of its key, and when it was made. Two columns that may
    /// be empty and an index; additive only.
    /// </summary>
    public partial class CalendarFeeds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "calendar_feed_created_at",
                table: "installers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "calendar_feed_hash",
                table: "installers",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_installers_calendar_feed_hash",
                table: "installers",
                column: "calendar_feed_hash",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_installers_calendar_feed_hash",
                table: "installers");

            migrationBuilder.DropColumn(
                name: "calendar_feed_created_at",
                table: "installers");

            migrationBuilder.DropColumn(
                name: "calendar_feed_hash",
                table: "installers");
        }
    }
}
