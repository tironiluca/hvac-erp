using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Which indoor units an outdoor one takes (§12): <c>outdoor_unit_matrices</c>, its <c>matrix_indoor_units</c> and the
    /// <c>matrix_combinations</c> of their sizes. Additive only.
    /// </summary>
    public partial class UnitMatrices : Migration
    {
        /// <summary>The tables this migration creates; all get row-level security (checked by the test suite).</summary>
        internal static readonly string[] SecuredTables = ["outdoor_unit_matrices", "matrix_indoor_units", "matrix_combinations"];

        /// <summary>Their references to other tenant-owned tables, each with a composite foreign key.</summary>
        internal static readonly TenantForeignKey[] ForeignKeys =
        [
            new("outdoor_unit_matrices", "product_id", "products", TenantDelete.Cascade),
            new("matrix_indoor_units", "matrix_id", "outdoor_unit_matrices", TenantDelete.Cascade),
            new("matrix_indoor_units", "product_id", "products", TenantDelete.Cascade),
            new("matrix_combinations", "matrix_id", "outdoor_unit_matrices", TenantDelete.Cascade),
        ];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "outdoor_unit_matrices",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<int>(type: "integer", nullable: false),
                    max_indoor_units = table.Column<int>(type: "integer", nullable: true),
                    source = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    updated_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    updated_by = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outdoor_unit_matrices", x => x.id);
                    table.CheckConstraint("ck_outdoor_unit_matrices_max", "max_indoor_units > 0");
                    table.ForeignKey(
                        name: "fk_outdoor_unit_matrices_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "matrix_combinations",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    matrix_id = table.Column<int>(type: "integer", nullable: false),
                    sizes = table.Column<string>(type: "character varying(250)", maxLength: 250, nullable: false),
                    cooling_kw = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    heating_kw = table.Column<decimal>(type: "numeric(12,2)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matrix_combinations", x => x.id);
                    table.CheckConstraint("ck_matrix_combinations_kw", "cooling_kw >= 0 AND heating_kw >= 0");
                    table.ForeignKey(
                        name: "fk_matrix_combinations_outdoor_unit_matrices_matrix_id",
                        column: x => x.matrix_id,
                        principalTable: "outdoor_unit_matrices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "matrix_indoor_units",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    matrix_id = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<int>(type: "integer", nullable: false),
                    size = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matrix_indoor_units", x => x.id);
                    table.ForeignKey(
                        name: "fk_matrix_indoor_units_outdoor_unit_matrices_matrix_id",
                        column: x => x.matrix_id,
                        principalTable: "outdoor_unit_matrices",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_matrix_indoor_units_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_matrix_combinations_matrix_id_sizes",
                table: "matrix_combinations",
                columns: new[] { "matrix_id", "sizes" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_matrix_indoor_units_matrix_id_product_id",
                table: "matrix_indoor_units",
                columns: new[] { "matrix_id", "product_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_matrix_indoor_units_product_id",
                table: "matrix_indoor_units",
                column: "product_id");

            migrationBuilder.CreateIndex(
                name: "ix_outdoor_unit_matrices_product_id",
                table: "outdoor_unit_matrices",
                column: "product_id",
                unique: true);

            migrationBuilder.Sql(TenancySql.AddTenantKey("outdoor_unit_matrices")); // its lines refer to it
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
                name: "matrix_combinations");

            migrationBuilder.DropTable(
                name: "matrix_indoor_units");

            migrationBuilder.DropTable(
                name: "outdoor_unit_matrices");
        }
    }
}
