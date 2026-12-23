using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Making one client of two (§8): <c>client_former_codes</c> keeps the code of the one that went,
    /// <c>client_distinctions</c> the pairs said not to be the same, and the audit log takes the action <c>Merged</c>.
    /// Additive, and the check constraint only widens, so the previous release keeps working.
    /// </summary>
    public partial class ClientMerges : Migration
    {
        /// <summary>The tables this migration creates; all get row-level security (checked by the test suite).</summary>
        internal static readonly string[] SecuredTables = ["client_former_codes", "client_distinctions"];

        /// <summary>Their references to other tenant-owned tables, each with a composite foreign key.</summary>
        internal static readonly TenantForeignKey[] ForeignKeys =
        [
            new("client_former_codes", "client_id", "clients", TenantDelete.Cascade),
            new("client_distinctions", "first_client_id", "clients", TenantDelete.Cascade),
            new("client_distinctions", "second_client_id", "clients", TenantDelete.Cascade),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_entries_action",
                table: "audit_entries");

            migrationBuilder.CreateTable(
                name: "client_distinctions",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    first_client_id = table.Column<int>(type: "integer", nullable: false),
                    second_client_id = table.Column<int>(type: "integer", nullable: false),
                    marked_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    marked_by = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_distinctions", x => x.id);
                    table.CheckConstraint("ck_client_distinctions_order", "first_client_id < second_client_id");
                    table.ForeignKey(
                        name: "fk_client_distinctions_clients_first_client_id",
                        column: x => x.first_client_id,
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_client_distinctions_clients_second_client_id",
                        column: x => x.second_client_id,
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "client_former_codes",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    client_id = table.Column<int>(type: "integer", nullable: false),
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    merged_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    merged_by = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_former_codes", x => x.id);
                    table.ForeignKey(
                        name: "fk_client_former_codes_clients_client_id",
                        column: x => x.client_id,
                        principalTable: "clients",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_entries_action",
                table: "audit_entries",
                sql: "action IN ('Created', 'Updated', 'Deleted', 'Exported', 'Merged')");

            migrationBuilder.CreateIndex(
                name: "ix_client_distinctions_first_client_id_second_client_id",
                table: "client_distinctions",
                columns: new[] { "first_client_id", "second_client_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_client_distinctions_second_client_id",
                table: "client_distinctions",
                column: "second_client_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_former_codes_client_id",
                table: "client_former_codes",
                column: "client_id");

            migrationBuilder.CreateIndex(
                name: "ix_client_former_codes_tenant_id_code",
                table: "client_former_codes",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            // Members read them; only an Admin merges.
            var policies = new StringBuilder();
            foreach (var table in SecuredTables)
            {
                migrationBuilder.Sql(TenancySql.AddTenantReference(table));
                migrationBuilder.Sql(EnableFor(table));
                TenancySql.AppendPolicies(policies, table, TenantPolicyShape.Catalogue);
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
                name: "client_distinctions");

            migrationBuilder.DropTable(
                name: "client_former_codes");

            // The narrower constraint cannot hold entries of merges: they go with the rollback.
            migrationBuilder.Sql("DELETE FROM audit_entries WHERE action = 'Merged';");

            migrationBuilder.DropCheckConstraint(
                name: "ck_audit_entries_action",
                table: "audit_entries");

            migrationBuilder.AddCheckConstraint(
                name: "ck_audit_entries_action",
                table: "audit_entries",
                sql: "action IN ('Created', 'Updated', 'Deleted', 'Exported')");
        }
    }
}
