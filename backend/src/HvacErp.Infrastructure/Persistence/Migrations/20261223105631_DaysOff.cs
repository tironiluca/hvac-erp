using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// <c>days_off</c> (§14): the company's holidays and closures, and its installers' leave, which planning asks
    /// about. Additive only.
    /// </summary>
    public partial class DaysOff : Migration
    {
        /// <summary>The tables this migration creates; all get row-level security (checked by the test suite).</summary>
        internal static readonly string[] SecuredTables = ["days_off"];

        /// <summary>Their references to other tenant-owned tables, each with a composite foreign key.</summary>
        internal static readonly TenantForeignKey[] ForeignKeys = [new("days_off", "installer_id", "installers", TenantDelete.Cascade)];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "days_off",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    installer_id = table.Column<int>(type: "integer", nullable: true),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    first_day = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_day = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    slot = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    every_year = table.Column<bool>(type: "boolean", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_days_off", x => x.id);
                    table.CheckConstraint("ck_days_off_days", "last_day >= first_day AND (slot IS NULL OR (slot IN ('Morning', 'Afternoon') AND last_day = first_day))");
                    table.CheckConstraint("ck_days_off_kind", "(installer_id IS NULL) = (name IS NOT NULL) AND (installer_id IS NULL OR NOT every_year)");
                    table.ForeignKey(
                        name: "fk_days_off_installers_installer_id",
                        column: x => x.installer_id,
                        principalTable: "installers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_days_off_installer_id",
                table: "days_off",
                column: "installer_id");

            migrationBuilder.CreateIndex(
                name: "ix_days_off_tenant_id_first_day_id",
                table: "days_off",
                columns: new[] { "tenant_id", "first_day", "id" });

            var policies = new StringBuilder();
            foreach (var table in SecuredTables)
            {
                migrationBuilder.Sql(TenancySql.AddTenantReference(table));
                migrationBuilder.Sql(EnableFor(table));
                TenancySql.AppendPolicies(policies, table, TenantPolicyShape.Planning);
            }
            foreach (var key in ForeignKeys)
            {
                migrationBuilder.Sql(TenancySql.AddForeignKey(key));
            }
            migrationBuilder.Sql(OnSupabaseOnly(policies.ToString()));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "days_off");
        }
    }
}
