using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// <c>installers.store_id</c> (§6): the only store an installer works for. Nobody has one to begin with,
    /// so everyone keeps working for every store.
    /// </summary>
    public partial class InstallerStores : Migration
    {
        /// <summary>The new reference to a tenant-owned table, with a composite foreign key (checked by the test suite).</summary>
        internal static readonly TenantForeignKey[] ForeignKeys =
            [new("installers", "store_id", "stores", TenantDelete.Restrict)];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "store_id",
                table: "installers",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "ix_installers_store_id",
                table: "installers",
                column: "store_id");

            migrationBuilder.AddForeignKey(
                name: "fk_installers_stores_store_id",
                table: "installers",
                column: "store_id",
                principalTable: "stores",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            foreach (var key in ForeignKeys)
            {
                migrationBuilder.Sql(TenancySql.AddForeignKey(key));
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var key in ForeignKeys)
            {
                migrationBuilder.Sql(TenancySql.DropConstraint(key.Table, key.ConstraintName));
            }

            migrationBuilder.DropForeignKey(
                name: "fk_installers_stores_store_id",
                table: "installers");

            migrationBuilder.DropIndex(
                name: "ix_installers_store_id",
                table: "installers");

            migrationBuilder.DropColumn(
                name: "store_id",
                table: "installers");
        }
    }
}
