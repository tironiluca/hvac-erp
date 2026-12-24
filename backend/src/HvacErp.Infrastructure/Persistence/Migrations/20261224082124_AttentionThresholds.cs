using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// From when on something needs attention, set by each company (§7): <c>attention_limits</c>. A company without a row
    /// keeps the limits there were. Additive only.
    /// </summary>
    public partial class AttentionThresholds : Migration
    {
        /// <summary>The tables this migration creates; all get row-level security (checked by the test suite).</summary>
        internal static readonly string[] SecuredTables = ["attention_limits"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "attention_limits",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    idle_quote_days = table.Column<int>(type: "integer", nullable: false),
                    quote_days = table.Column<int>(type: "integer", nullable: false),
                    appointment_days = table.Column<int>(type: "integer", nullable: false),
                    stalled_export_hours = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_attention_limits", x => x.id);
                    table.CheckConstraint("ck_attention_limits_range", "idle_quote_days > 0 AND quote_days > idle_quote_days AND appointment_days > 0 AND stalled_export_hours > 0");
                    table.ForeignKey(
                        name: "fk_attention_limits_tenants_tenant_id",
                        column: x => x.tenant_id,
                        principalTable: "tenants",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_attention_limits_tenant_id",
                table: "attention_limits",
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
                name: "attention_limits");
        }
    }
}
