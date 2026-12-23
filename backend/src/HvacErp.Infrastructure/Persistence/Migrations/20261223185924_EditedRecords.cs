using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Which version of a client, quote or repair someone has open, so that saving it does not undo an edit made in between,
    /// and who edited it last. The token's default is a constant: adding it is instant, and the previous release, which does
    /// not know the column, can still add records.
    /// </summary>
    public partial class EditedRecords : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "concurrency_token",
                table: "repairs",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "repairs",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "updated_by",
                table: "repairs",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "concurrency_token",
                table: "quotes",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "quotes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "updated_by",
                table: "quotes",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "concurrency_token",
                table: "clients",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<DateTime>(
                name: "updated_at",
                table: "clients",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "updated_by",
                table: "clients",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "concurrency_token",
                table: "repairs");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "repairs");

            migrationBuilder.DropColumn(
                name: "updated_by",
                table: "repairs");

            migrationBuilder.DropColumn(
                name: "concurrency_token",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "updated_by",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "concurrency_token",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "updated_at",
                table: "clients");

            migrationBuilder.DropColumn(
                name: "updated_by",
                table: "clients");
        }
    }
}
