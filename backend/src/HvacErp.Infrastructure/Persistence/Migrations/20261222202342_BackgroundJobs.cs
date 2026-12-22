using System;
using Microsoft.EntityFrameworkCore.Migrations;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// <c>jobs</c> (§20): one row per background job, with its next run and how the last one ended; also the
    /// lock that keeps two API instances from running it at once. It belongs to the deployment, not to a
    /// company, and only the API reads or writes it. It starts empty: the runner adds the rows.
    /// </summary>
    public partial class BackgroundJobs : Migration
    {
        /// <summary>Row-level security on, no policy and no grant: the Data API sees nothing (checked by the test suite).</summary>
        internal static readonly string[] ServerOnlyTables = ["jobs"];

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "jobs",
                columns: table => new
                {
                    name = table.Column<string>(type: "character varying(50)", maxLength: 50, nullable: false),
                    next_run_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    last_started_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_finished_at = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    last_outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    last_error = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    failures = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_jobs", x => x.name);
                    table.CheckConstraint("ck_jobs_last_outcome", "last_outcome IN ('Succeeded', 'Idle', 'Failed')");
                });

            foreach (var table in ServerOnlyTables)
            {
                migrationBuilder.Sql(EnableFor(table));
                migrationBuilder.Sql(OnSupabaseOnly($"""REVOKE ALL ON public."{table}" FROM anon, authenticated;"""));
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "jobs");
        }
    }
}
