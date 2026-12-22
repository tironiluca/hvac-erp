using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Refrigerants and kinds of record for the F-Gas register (§17): the lookups <c>refrigerants</c> (with
    /// their global warming potential) and <c>f_gas_record_types</c>; on each record its refrigerant, type,
    /// tonnes of CO₂ equivalent, leak-check result, technician and certificates; and the certificate of an
    /// installer and of the company. Existing records are filled in from what they already say: the gas as
    /// typed stays, and one that names no refrigerant of the list keeps only that. Every column is
    /// nullable, so the previous release keeps writing.
    /// </summary>
    public partial class FGasRefrigerants : Migration
    {
        /// <summary>The lookups this migration creates, shared by every company (checked by the test suite).</summary>
        internal static readonly string[] PlatformTables = ["refrigerants", "f_gas_record_types"];

        /// <summary>The new reference to a tenant-owned table, with a composite foreign key.</summary>
        internal static readonly TenantForeignKey[] ForeignKeys =
            [new("f_gas_records", "technician_id", "installers", TenantDelete.Restrict)];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "f_gas_certificate_expires_on",
                table: "tenants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "f_gas_certificate_number",
                table: "tenants",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "f_gas_certificate_expires_on",
                table: "installers",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "f_gas_certificate_number",
                table: "installers",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "co2_equivalent_tonnes",
                table: "f_gas_records",
                type: "numeric(12,4)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "company_certificate",
                table: "f_gas_records",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "leak_found",
                table: "f_gas_records",
                type: "boolean",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "refrigerant_code",
                table: "f_gas_records",
                type: "character varying(20)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "technician_certificate",
                table: "f_gas_records",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "technician_id",
                table: "f_gas_records",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "type",
                table: "f_gas_records",
                type: "character varying(30)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "f_gas_record_types",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    movement = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    color = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_f_gas_record_types", x => x.code);
                });

            migrationBuilder.CreateTable(
                name: "refrigerants",
                columns: table => new
                {
                    code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    gwp = table.Column<decimal>(type: "numeric(10,3)", nullable: false),
                    safety_class = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true),
                    label = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    color = table.Column<string>(type: "character varying(9)", maxLength: 9, nullable: true),
                    sort_order = table.Column<int>(type: "integer", nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_refrigerants", x => x.code);
                });

            migrationBuilder.CreateIndex(
                name: "ix_f_gas_records_refrigerant_code",
                table: "f_gas_records",
                column: "refrigerant_code");

            migrationBuilder.CreateIndex(
                name: "ix_f_gas_records_technician_id",
                table: "f_gas_records",
                column: "technician_id");

            migrationBuilder.CreateIndex(
                name: "ix_f_gas_records_tenant_id_recorded_at_id",
                table: "f_gas_records",
                columns: new[] { "tenant_id", "recorded_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_f_gas_records_type",
                table: "f_gas_records",
                column: "type");

            migrationBuilder.AddForeignKey(
                name: "fk_f_gas_records_f_gas_record_types_type",
                table: "f_gas_records",
                column: "type",
                principalTable: "f_gas_record_types",
                principalColumn: "code",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_f_gas_records_installers_technician_id",
                table: "f_gas_records",
                column: "technician_id",
                principalTable: "installers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_f_gas_records_refrigerants_refrigerant_code",
                table: "f_gas_records",
                column: "refrigerant_code",
                principalTable: "refrigerants",
                principalColumn: "code",
                onDelete: ReferentialAction.Restrict);

            // Global warming potentials of Regulation (EU) 2024/573: its Annex I for a single gas, the average
            // of the components by mass for a blend (Annex VI). DevDataSeeder has the same rows.
            migrationBuilder.Sql("""
                INSERT INTO refrigerants (code, label, gwp, safety_class, sort_order, active) VALUES
                    ('R32',   'R32',                  675,   'A2L', 10,  true),
                    ('R410A', 'R410A',                2088,  'A1',  20,  true),
                    ('R290',  'R290 (propane)',       0.02,  'A3',  30,  true),
                    ('R454B', 'R454B',                465,   'A2L', 40,  true),
                    ('R454C', 'R454C',                146,   'A2L', 50,  true),
                    ('R407C', 'R407C',                1774,  'A1',  60,  true),
                    ('R407F', 'R407F',                1825,  'A1',  70,  true),
                    ('R134a', 'R134a',                1430,  'A1',  80,  true),
                    ('R513A', 'R513A',                630,   'A1',  90,  true),
                    ('R404A', 'R404A',                3922,  'A1',  100, true),
                    ('R507A', 'R507A',                3985,  'A1',  110, true),
                    ('R448A', 'R448A',                1386,  'A1',  120, true),
                    ('R449A', 'R449A',                1396,  'A1',  130, true),
                    ('R744',  'R744 (carbon dioxide)', 1,    'A1',  140, true)
                ON CONFLICT (code) DO NOTHING;

                INSERT INTO f_gas_record_types (code, label, movement, sort_order, active) VALUES
                    ('InitialCharge',   'Initial charge',   'Charge',   10, true),
                    ('TopUp',           'Top-up',           'Charge',   20, true),
                    ('Recovery',        'Recovery',         'Recovery', 30, true),
                    ('LeakCheck',       'Leak check',       'None',     40, true),
                    ('LeakRepair',      'Leak repair',      'None',     50, true),
                    ('Decommissioning', 'Decommissioning',  'Recovery', 60, true)
                ON CONFLICT (code) DO NOTHING;

                UPDATE f_gas_records SET type = CASE WHEN is_refill THEN 'TopUp' ELSE 'InitialCharge' END;

                UPDATE f_gas_records f
                SET refrigerant_code = r.code, co2_equivalent_tonnes = round(f.kilograms_of_gas * r.gwp / 1000, 4)
                FROM refrigerants r
                WHERE upper(regexp_replace(f.gas_type, '[[:space:].-]', '', 'g')) = upper(r.code);
                """);

            foreach (var key in ForeignKeys)
            {
                migrationBuilder.Sql(TenancySql.AddForeignKey(key));
            }

            var policies = new StringBuilder();
            foreach (var table in PlatformTables)
            {
                migrationBuilder.Sql(EnableFor(table));
                TenancySql.AppendPolicies(policies, table, TenantPolicyShape.Platform);
            }
            migrationBuilder.Sql(OnSupabaseOnly(policies.ToString()));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_f_gas_records_f_gas_record_types_type",
                table: "f_gas_records");

            migrationBuilder.DropForeignKey(
                name: "fk_f_gas_records_installers_technician_id",
                table: "f_gas_records");

            migrationBuilder.DropForeignKey(
                name: "fk_f_gas_records_refrigerants_refrigerant_code",
                table: "f_gas_records");

            migrationBuilder.DropTable(
                name: "f_gas_record_types");

            migrationBuilder.DropTable(
                name: "refrigerants");

            migrationBuilder.DropIndex(
                name: "ix_f_gas_records_refrigerant_code",
                table: "f_gas_records");

            migrationBuilder.DropIndex(
                name: "ix_f_gas_records_technician_id",
                table: "f_gas_records");

            migrationBuilder.DropIndex(
                name: "ix_f_gas_records_tenant_id_recorded_at_id",
                table: "f_gas_records");

            migrationBuilder.DropIndex(
                name: "ix_f_gas_records_type",
                table: "f_gas_records");

            migrationBuilder.DropColumn(
                name: "f_gas_certificate_expires_on",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "f_gas_certificate_number",
                table: "tenants");

            migrationBuilder.DropColumn(
                name: "f_gas_certificate_expires_on",
                table: "installers");

            migrationBuilder.DropColumn(
                name: "f_gas_certificate_number",
                table: "installers");

            migrationBuilder.DropColumn(
                name: "co2_equivalent_tonnes",
                table: "f_gas_records");

            migrationBuilder.DropColumn(
                name: "company_certificate",
                table: "f_gas_records");

            migrationBuilder.DropColumn(
                name: "leak_found",
                table: "f_gas_records");

            migrationBuilder.DropColumn(
                name: "refrigerant_code",
                table: "f_gas_records");

            migrationBuilder.DropColumn(
                name: "technician_certificate",
                table: "f_gas_records");

            migrationBuilder.DropColumn(
                name: "technician_id",
                table: "f_gas_records");

            migrationBuilder.DropColumn(
                name: "type",
                table: "f_gas_records");
        }
    }
}
