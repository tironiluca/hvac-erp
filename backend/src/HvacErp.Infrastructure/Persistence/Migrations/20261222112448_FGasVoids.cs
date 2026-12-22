using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// <c>f_gas_record_voids</c> (§17): the correcting entry of an F-Gas record made in error. It also drops
    /// the policies that let a member change or delete a record, which is append-only from here on. No row
    /// is touched.
    /// </summary>
    public partial class FGasVoids : Migration
    {
        /// <summary>The tables this migration creates (checked by the test suite).</summary>
        internal static readonly string[] SecuredTables = ["f_gas_record_voids"];

        /// <summary>Read and insert only, visible exactly when their record is.</summary>
        internal static readonly (string Table, string Parent, string ParentKey)[] AppendOnlyChildTables =
            [("f_gas_record_voids", "f_gas_records", "f_gas_record_id")];

        /// <summary>Their references to other tenant-owned tables, each with a composite foreign key.</summary>
        internal static readonly TenantForeignKey[] ForeignKeys =
            [new("f_gas_record_voids", "f_gas_record_id", "f_gas_records", TenantDelete.Cascade)];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "f_gas_record_voids",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    f_gas_record_id = table.Column<int>(type: "integer", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    voided_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    voided_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_f_gas_record_voids", x => x.id);
                    table.ForeignKey(
                        name: "fk_f_gas_record_voids_f_gas_records_f_gas_record_id",
                        column: x => x.f_gas_record_id,
                        principalTable: "f_gas_records",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_f_gas_record_voids_f_gas_record_id",
                table: "f_gas_record_voids",
                column: "f_gas_record_id",
                unique: true);

            foreach (var table in SecuredTables)
            {
                migrationBuilder.Sql(TenancySql.AddTenantReference(table));
                migrationBuilder.Sql(EnableFor(table));
            }
            migrationBuilder.Sql(TenancySql.AddTenantKey("f_gas_records")); // nothing referenced them before
            foreach (var key in ForeignKeys)
            {
                migrationBuilder.Sql(TenancySql.AddForeignKey(key));
            }

            var policies = new StringBuilder();
            foreach (var (table, parent, parentKey) in AppendOnlyChildTables)
            {
                TenancySql.AppendPolicies(policies, table, TenantPolicyShape.AppendOnlyChild, parent, parentKey);
            }
            policies.AppendLine("""
                DROP POLICY IF EXISTS f_gas_records_update ON public.f_gas_records;
                DROP POLICY IF EXISTS f_gas_records_delete ON public.f_gas_records;
                """);
            migrationBuilder.Sql(OnSupabaseOnly(policies.ToString()));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "f_gas_record_voids");

            migrationBuilder.Sql(TenancySql.DropTenantKey("f_gas_records"));

            // The records' four policies again, as MultiTenancy made them.
            migrationBuilder.Sql(DropAllPolicies(["f_gas_records"]));
            var policies = new StringBuilder();
            TenancySql.AppendPolicies(policies, "f_gas_records", TenantPolicyShape.StoreRecord);
            migrationBuilder.Sql(OnSupabaseOnly(policies.ToString()));
        }
    }
}
