using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// <c>quote_follow_ups</c> (§13): what there is to do about a quote, by when and by whom. A line of
    /// the quote, so its store and row-level security follow the quote's. Additive only.
    /// </summary>
    public partial class QuoteFollowUps : Migration
    {
        /// <summary>The tables this migration creates; all get row-level security (checked by the test suite).</summary>
        internal static readonly string[] SecuredTables = ["quote_follow_ups"];

        /// <summary>Those that follow a parent row, as in <see cref="MultiTenancy.ChildTables"/>.</summary>
        internal static readonly (string Table, string Parent, string ParentKey)[] ChildTables = [("quote_follow_ups", "quotes", "quote_id")];

        /// <summary>Their references to other tenant-owned tables, each with a composite foreign key.</summary>
        internal static readonly TenantForeignKey[] ForeignKeys = [new("quote_follow_ups", "quote_id", "quotes", TenantDelete.Cascade)];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "quote_follow_ups",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    tenant_id = table.Column<int>(type: "integer", nullable: false),
                    quote_id = table.Column<int>(type: "integer", nullable: false),
                    due_date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    owner_id = table.Column<Guid>(type: "uuid", nullable: true),
                    done_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    done_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    created_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_quote_follow_ups", x => x.id);
                    table.ForeignKey(
                        name: "fk_quote_follow_ups_quotes_quote_id",
                        column: x => x.quote_id,
                        principalTable: "quotes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_quote_follow_ups_users_owner_id",
                        column: x => x.owner_id,
                        principalTable: "users",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "ix_quote_follow_ups_owner_id",
                table: "quote_follow_ups",
                column: "owner_id");

            migrationBuilder.CreateIndex(
                name: "ix_quote_follow_ups_quote_id",
                table: "quote_follow_ups",
                column: "quote_id");

            migrationBuilder.CreateIndex(
                name: "ix_quote_follow_ups_tenant_id_owner_id_due_date",
                table: "quote_follow_ups",
                columns: new[] { "tenant_id", "owner_id", "due_date" },
                filter: "done_at IS NULL");

            foreach (var table in SecuredTables)
            {
                migrationBuilder.Sql(TenancySql.AddTenantReference(table));
                migrationBuilder.Sql(EnableFor(table));
            }
            foreach (var key in ForeignKeys)
            {
                migrationBuilder.Sql(TenancySql.AddForeignKey(key));
            }

            var policies = new StringBuilder();
            foreach (var (table, parent, parentKey) in ChildTables)
            {
                TenancySql.AppendPolicies(policies, table, TenantPolicyShape.Child, parent, parentKey);
            }
            migrationBuilder.Sql(OnSupabaseOnly(policies.ToString()));
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "quote_follow_ups");
        }
    }
}
