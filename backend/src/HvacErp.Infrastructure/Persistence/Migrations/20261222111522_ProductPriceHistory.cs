using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// <c>product_prices</c> (§12): what each product cost and since when. It starts with the prices the
    /// products have now, dated when the migration runs, since nothing earlier was kept. Also an index
    /// for the products list's default order. Additive only.
    /// </summary>
    public partial class ProductPriceHistory : Migration
    {
        /// <summary>The tables this migration creates: a history only the API writes and the company's Admin reads (checked by the test suite).</summary>
        internal static readonly string[] SecuredTables = ["product_prices"];

        /// <summary>Their references to other tenant-owned tables, each with a composite foreign key.</summary>
        internal static readonly TenantForeignKey[] ForeignKeys = [new("product_prices", "product_id", "products", TenantDelete.Cascade)];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "product_prices",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    product_id = table.Column<int>(type: "integer", nullable: false),
                    valid_from = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    price = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    price_prepared = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    price_not_prepared = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    hydronic_price = table.Column<decimal>(type: "numeric(12,2)", nullable: true),
                    extra_price = table.Column<decimal>(type: "numeric(12,2)", nullable: false),
                    changed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_product_prices", x => x.id);
                    table.ForeignKey(
                        name: "fk_product_prices_products_product_id",
                        column: x => x.product_id,
                        principalTable: "products",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_products_tenant_id_brand_model_id",
                table: "products",
                columns: new[] { "tenant_id", "brand", "model", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_product_prices_product_id_valid_from",
                table: "product_prices",
                columns: new[] { "product_id", "valid_from" });

            migrationBuilder.Sql("""
                INSERT INTO public.product_prices (tenant_id, product_id, valid_from, price, price_prepared, price_not_prepared, hydronic_price, extra_price)
                SELECT tenant_id, id, now(), price, price_prepared, price_not_prepared, hydronic_price, extra_price FROM public.products;
                """);

            var policies = new StringBuilder();
            foreach (var table in SecuredTables)
            {
                migrationBuilder.Sql(TenancySql.AddTenantReference(table));
                migrationBuilder.Sql(EnableFor(table));
                TenancySql.AppendPolicies(policies, table, TenantPolicyShape.AdminReadOnly);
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
                name: "product_prices");

            migrationBuilder.DropIndex(
                name: "ix_products_tenant_id_brand_model_id",
                table: "products");
        }
    }
}
