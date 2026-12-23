using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// How long a company's work takes (§14), to estimate the length of an installation: <c>installation_times</c>, and
    /// the hours of an extra on its type. Additive only.
    /// </summary>
    public partial class InstallationDuration : Migration
    {
        /// <summary>The tables this migration creates; all get row-level security (checked by the test suite).</summary>
        internal static readonly string[] SecuredTables = ["installation_times"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "installation_hours",
                table: "extra_types",
                type: "numeric(12,2)",
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.CreateTable(
                name: "installation_times",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    outdoor_unit_hours = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    indoor_unit_hours = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    prepared_indoor_unit_hours = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    air_outlet_hours = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    hours_per_day = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_installation_times", x => x.id);
                    table.CheckConstraint("ck_installation_times_hours", "outdoor_unit_hours >= 0 AND indoor_unit_hours >= 0 AND prepared_indoor_unit_hours >= 0 AND air_outlet_hours >= 0 AND hours_per_day > 0 AND hours_per_day <= 24");
                    table.ForeignKey(
                        name: "fk_installation_times_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_installation_times_tenant_id",
                table: "installation_times",
                column: "tenant_id",
                unique: true);

            var policies = new StringBuilder();
            foreach (var table in SecuredTables)
            {
                migrationBuilder.Sql(EnableFor(table));
                TenancySql.AppendPolicies(policies, table, TenantPolicyShape.Catalogue);
            }
            migrationBuilder.Sql(OnSupabaseOnly(policies.ToString()));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "installation_times");

            migrationBuilder.DropColumn(
                name: "installation_hours",
                table: "extra_types");
        }
    }
}
