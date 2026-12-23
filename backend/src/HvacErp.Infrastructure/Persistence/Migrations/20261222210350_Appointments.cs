using System;
using System.Text;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using static HvacErp.Infrastructure.Persistence.Migrations.RowLevelSecuritySql;

#nullable disable

namespace HvacErp.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// <c>appointments</c> (§14): installations and repair visits in one table. <c>scheduled_installations</c>
    /// and <c>installation_installers</c> are renamed, so installations keep their rows and ids (their links and
    /// PDF paths name them); the visits of <c>repair_schedule_entries</c> move in with new ids.
    /// <para>
    /// The previous release goes on working: each replaced table leaves a view of the same name and columns that
    /// reads and writes the new ones (<see cref="CreateViewsSql"/>). The views go one release later.
    /// </para>
    /// </summary>
    public partial class Appointments : Migration
    {
        /// <summary>The tables this migration creates; all get row-level security (checked by the test suite).</summary>
        internal static readonly string[] SecuredTables = ["appointments", "appointment_installers"];

        /// <summary>Those that live in one store, as in <see cref="MultiTenancy.StoreTables"/>.</summary>
        internal static readonly string[] StoreTables = ["appointments"];

        /// <summary>Those that follow a parent row, as in <see cref="MultiTenancy.ChildTables"/>.</summary>
        internal static readonly (string Table, string Parent, string ParentKey)[] ChildTables =
            [("appointment_installers", "appointments", "appointment_id")];

        /// <summary>Their references to other tenant-owned tables, each with a composite foreign key.</summary>
        internal static readonly TenantForeignKey[] ForeignKeys =
        [
            new("appointment_installers", "appointment_id", "appointments", TenantDelete.Cascade),
            new("appointment_installers", "installer_id", "installers", TenantDelete.Restrict),
            new("appointments", "quote_id", "quotes", TenantDelete.Restrict),
            new("appointments", "repair_id", "repairs", TenantDelete.Cascade),
        ];

        /// <summary>The tables it replaces, each by a view of the same name (the coverage tests subtract them).</summary>
        internal static readonly string[] ReplacedTables = ["scheduled_installations", "installation_installers", "repair_schedule_entries"];

        // Names Postgres keeps when a table is renamed. The composite keys are dropped and added again instead.
        private const string RenameUpSql = """
            ALTER SEQUENCE IF EXISTS public.scheduled_installations_id_seq RENAME TO appointments_id_seq;
            ALTER TABLE public.appointments RENAME CONSTRAINT uq_scheduled_installations_tenant_id_id TO uq_appointments_tenant_id_id;
            ALTER TABLE public.appointments RENAME CONSTRAINT fk_scheduled_installations_tenant TO fk_appointments_tenant;
            ALTER TABLE public.appointments RENAME CONSTRAINT fk_scheduled_installations_store TO fk_appointments_store;
            ALTER TABLE public.appointments RENAME CONSTRAINT fk_scheduled_installations_quote_id_tenant TO fk_appointments_quote_id_tenant;
            ALTER TABLE public.appointment_installers RENAME CONSTRAINT fk_installation_installers_tenant TO fk_appointment_installers_tenant;
            ALTER TABLE public.appointment_installers RENAME CONSTRAINT fk_installation_installers_installer_id_tenant TO fk_appointment_installers_installer_id_tenant;
            ALTER TABLE public.appointment_installers RENAME CONSTRAINT fk_installation_installers_scheduled_installation_id_tenant TO fk_appointment_installers_appointment_id_tenant;
            """;

        private const string RenameDownSql = """
            ALTER SEQUENCE IF EXISTS public.appointments_id_seq RENAME TO scheduled_installations_id_seq;
            ALTER TABLE public.scheduled_installations RENAME CONSTRAINT uq_appointments_tenant_id_id TO uq_scheduled_installations_tenant_id_id;
            ALTER TABLE public.scheduled_installations RENAME CONSTRAINT fk_appointments_tenant TO fk_scheduled_installations_tenant;
            ALTER TABLE public.scheduled_installations RENAME CONSTRAINT fk_appointments_store TO fk_scheduled_installations_store;
            ALTER TABLE public.scheduled_installations RENAME CONSTRAINT fk_appointments_quote_id_tenant TO fk_scheduled_installations_quote_id_tenant;
            ALTER TABLE public.installation_installers RENAME CONSTRAINT fk_appointment_installers_tenant TO fk_installation_installers_tenant;
            ALTER TABLE public.installation_installers RENAME CONSTRAINT fk_appointment_installers_installer_id_tenant TO fk_installation_installers_installer_id_tenant;
            ALTER TABLE public.installation_installers RENAME CONSTRAINT fk_appointment_installers_appointment_id_tenant TO fk_installation_installers_scheduled_installation_id_tenant;
            """;

        // New ids start above every id either table has used, so an old link to a visit finds nothing rather
        // than something else. The visits are counted afterwards: a lost one undoes the migration.
        private const string MoveVisitsSql = """
            SELECT setval(pg_get_serial_sequence('public.appointments', 'id'), GREATEST(
                nextval(pg_get_serial_sequence('public.appointments', 'id')),
                (SELECT max(id) FROM public.appointments), (SELECT max(id) FROM public.repair_schedule_entries)))
            WHERE EXISTS (SELECT 1 FROM public.repair_schedule_entries);

            WITH visits AS MATERIALIZED (
                SELECT v.*, nextval(pg_get_serial_sequence('public.appointments', 'id'))::integer AS appointment_id
                FROM (SELECT e.*, r.store_id FROM public.repair_schedule_entries e JOIN public.repairs r ON r.id = e.repair_id ORDER BY e.id) v
            ), moved AS (
                INSERT INTO public.appointments (id, tenant_id, store_id, type, repair_id, date, notes, concurrency_token)
                SELECT appointment_id, tenant_id, store_id, 'Repair', repair_id, date, notes, gen_random_uuid() FROM visits
            )
            INSERT INTO public.appointment_installers (appointment_id, installer_id, tenant_id)
            SELECT appointment_id, installer_id, tenant_id FROM visits WHERE installer_id IS NOT NULL;

            DO $do$
            BEGIN
                IF (SELECT count(*) FROM public.appointments WHERE type = 'Repair') <> (SELECT count(*) FROM public.repair_schedule_entries)
                   OR (SELECT count(*) FROM public.appointment_installers i JOIN public.appointments a ON a.id = i.appointment_id WHERE a.type = 'Repair')
                      <> (SELECT count(installer_id) FROM public.repair_schedule_entries) THEN
                    RAISE EXCEPTION 'Not every repair visit was moved to appointments.';
                END IF;
            END
            $do$;
            """;

        // Back to one installer per visit: the first, should there be several by then.
        private const string MoveVisitsBackSql = """
            INSERT INTO public.repair_schedule_entries (id, tenant_id, repair_id, installer_id, date, notes)
            SELECT a.id, a.tenant_id, a.repair_id,
                (SELECT min(i.installer_id) FROM public.appointment_installers i WHERE i.appointment_id = a.id), a.date, left(a.notes, 1000)
            FROM public.appointments a WHERE a.type = 'Repair';
            SELECT setval(pg_get_serial_sequence('public.repair_schedule_entries', 'id'), max(id))
            FROM public.repair_schedule_entries HAVING count(*) > 0;
            DELETE FROM public.appointments WHERE type = 'Repair';
            """;

        /// <summary>
        /// What the previous release still reads and writes, during the deploy and after a rollback. The
        /// first two are simple enough for Postgres to write through by itself. <c>security_invoker</c>:
        /// the policies of the tables behind them apply to whoever asks, as they did before.
        /// </summary>
        private const string CreateViewsSql = """
            CREATE VIEW public.scheduled_installations WITH (security_invoker = true) AS
                SELECT id, quote_id, date, slot, notes, report_pdf_path, concurrency_token, updated_at, updated_by,
                    floor_plan_sketch_json, store_id, tenant_id, type
                FROM public.appointments WHERE type = 'Installation';
            ALTER VIEW public.scheduled_installations ALTER COLUMN type SET DEFAULT 'Installation';

            CREATE VIEW public.installation_installers WITH (security_invoker = true) AS
                SELECT i.appointment_id AS scheduled_installation_id, i.installer_id, i.tenant_id
                FROM public.appointment_installers i
                WHERE EXISTS (SELECT 1 FROM public.appointments a WHERE a.id = i.appointment_id AND a.type = 'Installation');

            CREATE VIEW public.repair_schedule_entries WITH (security_invoker = true) AS
                SELECT a.id, a.repair_id,
                    (SELECT min(i.installer_id) FROM public.appointment_installers i WHERE i.appointment_id = a.id) AS installer_id,
                    a.date, a.notes, a.tenant_id
                FROM public.appointments a WHERE a.type = 'Repair';

            CREATE FUNCTION public.write_repair_schedule_entry() RETURNS trigger LANGUAGE plpgsql SET search_path = '' AS $fn$
            BEGIN
                IF TG_OP = 'DELETE' THEN
                    DELETE FROM public.appointments WHERE id = OLD.id;
                    RETURN CASE WHEN FOUND THEN OLD END;
                END IF;

                IF TG_OP = 'INSERT' THEN
                    INSERT INTO public.appointments (tenant_id, store_id, type, repair_id, date, notes, concurrency_token)
                    SELECT NEW.tenant_id, r.store_id, 'Repair', r.id, NEW.date, NEW.notes, gen_random_uuid()
                    FROM public.repairs r WHERE r.id = NEW.repair_id
                    RETURNING id INTO NEW.id;
                    IF NOT FOUND THEN
                        RAISE foreign_key_violation USING MESSAGE = 'There is no repair with this id.';
                    END IF;
                ELSE
                    UPDATE public.appointments
                    SET repair_id = NEW.repair_id, date = NEW.date, notes = NEW.notes, concurrency_token = gen_random_uuid()
                    WHERE id = OLD.id;
                    IF NOT FOUND THEN
                        RETURN NULL;
                    END IF;
                    DELETE FROM public.appointment_installers
                    WHERE appointment_id = OLD.id AND installer_id IS DISTINCT FROM NEW.installer_id;
                END IF;

                IF NEW.installer_id IS NOT NULL THEN
                    INSERT INTO public.appointment_installers (appointment_id, installer_id, tenant_id)
                    VALUES (NEW.id, NEW.installer_id, NEW.tenant_id) ON CONFLICT DO NOTHING;
                END IF;
                RETURN NEW;
            END
            $fn$;
            REVOKE ALL ON FUNCTION public.write_repair_schedule_entry() FROM PUBLIC;
            CREATE TRIGGER write_through INSTEAD OF INSERT OR UPDATE OR DELETE ON public.repair_schedule_entries
                FOR EACH ROW EXECUTE FUNCTION public.write_repair_schedule_entry();
            """;

        private const string DropViewsSql = """
            DROP VIEW public.repair_schedule_entries;
            DROP FUNCTION public.write_repair_schedule_entry();
            DROP VIEW public.installation_installers;
            DROP VIEW public.scheduled_installations;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DropAllPolicies(["scheduled_installations", "installation_installers"]));

            // scheduled_installations → appointments
            migrationBuilder.DropForeignKey(name: "fk_scheduled_installations_day_slots_slot", table: "scheduled_installations");
            migrationBuilder.DropForeignKey(name: "fk_scheduled_installations_quotes_quote_id", table: "scheduled_installations");
            migrationBuilder.DropForeignKey(
                name: "fk_installation_installers_scheduled_installations_scheduled_i", table: "installation_installers");
            migrationBuilder.DropForeignKey(
                name: "fk_installation_installers_installers_installer_id", table: "installation_installers");
            migrationBuilder.DropPrimaryKey(name: "pk_installation_installers", table: "installation_installers");
            migrationBuilder.DropPrimaryKey(name: "pk_scheduled_installations", table: "scheduled_installations");

            migrationBuilder.RenameTable(name: "scheduled_installations", newName: "appointments");
            migrationBuilder.RenameIndex(
                name: "ix_scheduled_installations_tenant_id_store_id", table: "appointments", newName: "ix_appointments_tenant_id_store_id");
            migrationBuilder.RenameIndex(
                name: "ix_scheduled_installations_tenant_id_date_id", table: "appointments", newName: "ix_appointments_tenant_id_date_id");
            migrationBuilder.RenameIndex(name: "ix_scheduled_installations_slot", table: "appointments", newName: "ix_appointments_slot");
            migrationBuilder.RenameIndex(name: "ix_scheduled_installations_quote_id", table: "appointments", newName: "ix_appointments_quote_id");

            // installation_installers → appointment_installers
            migrationBuilder.RenameTable(name: "installation_installers", newName: "appointment_installers");
            migrationBuilder.RenameColumn(name: "scheduled_installation_id", table: "appointment_installers", newName: "appointment_id");
            migrationBuilder.RenameIndex(
                name: "ix_installation_installers_installer_id", table: "appointment_installers", newName: "ix_appointment_installers_installer_id");
            migrationBuilder.Sql(RenameUpSql);

            migrationBuilder.AlterColumn<string>(
                name: "slot",
                table: "appointments",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(30)",
                oldMaxLength: 30);

            migrationBuilder.AlterColumn<int>(
                name: "quote_id",
                table: "appointments",
                type: "integer",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "integer");

            migrationBuilder.AddColumn<int>(
                name: "repair_id",
                table: "appointments",
                type: "integer",
                nullable: true);

            // What is there already is an installation; from here on a row must say what it is.
            migrationBuilder.AddColumn<string>(
                name: "type",
                table: "appointments",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Installation");
            migrationBuilder.Sql(TenancySql.DropDefault("appointments", "type"));

            migrationBuilder.AddPrimaryKey(name: "pk_appointments", table: "appointments", column: "id");
            migrationBuilder.AddPrimaryKey(
                name: "pk_appointment_installers", table: "appointment_installers", columns: new[] { "appointment_id", "installer_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_appointment_installers_appointments_appointment_id",
                table: "appointment_installers",
                column: "appointment_id",
                principalTable: "appointments",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_appointment_installers_installers_installer_id",
                table: "appointment_installers",
                column: "installer_id",
                principalTable: "installers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_appointments_day_slots_slot",
                table: "appointments",
                column: "slot",
                principalTable: "day_slots",
                principalColumn: "code",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_appointments_quotes_quote_id",
                table: "appointments",
                column: "quote_id",
                principalTable: "quotes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            // repair_schedule_entries → appointments
            migrationBuilder.Sql(MoveVisitsSql);
            migrationBuilder.DropTable(name: "repair_schedule_entries");

            migrationBuilder.CreateIndex(name: "ix_appointments_repair_id", table: "appointments", column: "repair_id");
            migrationBuilder.AddForeignKey(
                name: "fk_appointments_repairs_repair_id",
                table: "appointments",
                column: "repair_id",
                principalTable: "repairs",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
            migrationBuilder.Sql(TenancySql.AddForeignKey(ForeignKeys[^1]));

            migrationBuilder.AddCheckConstraint(
                name: "ck_appointments_type",
                table: "appointments",
                sql: "(type = 'Installation' AND quote_id IS NOT NULL AND repair_id IS NULL AND slot IS NOT NULL) OR (type = 'Repair' AND repair_id IS NOT NULL AND quote_id IS NULL)");

            // Row-level security stayed on through the renames; the policies are written for the new names.
            var policies = new StringBuilder();
            TenancySql.AppendPolicies(policies, "appointments", TenantPolicyShape.StoreRecord);
            foreach (var (table, parent, parentKey) in ChildTables)
            {
                TenancySql.AppendPolicies(policies, table, TenantPolicyShape.Child, parent, parentKey);
            }
            migrationBuilder.Sql(OnSupabaseOnly(policies.ToString()));

            migrationBuilder.Sql(CreateViewsSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(DropViewsSql);
            migrationBuilder.Sql(DropAllPolicies(SecuredTables));

            migrationBuilder.CreateTable(
                name: "repair_schedule_entries",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    repair_id = table.Column<int>(type: "integer", nullable: false),
                    installer_id = table.Column<int>(type: "integer", nullable: true),
                    date = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    tenant_id = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_repair_schedule_entries", x => x.id);
                    table.ForeignKey(
                        name: "fk_repair_schedule_entries_installers_installer_id",
                        column: x => x.installer_id,
                        principalTable: "installers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "fk_repair_schedule_entries_repairs_repair_id",
                        column: x => x.repair_id,
                        principalTable: "repairs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });
            migrationBuilder.CreateIndex(
                name: "ix_repair_schedule_entries_installer_id", table: "repair_schedule_entries", column: "installer_id");
            migrationBuilder.CreateIndex(
                name: "ix_repair_schedule_entries_repair_id", table: "repair_schedule_entries", column: "repair_id");
            migrationBuilder.Sql(TenancySql.AddTenantReference("repair_schedule_entries"));
            migrationBuilder.Sql(TenancySql.AddForeignKey(new("repair_schedule_entries", "installer_id", "installers", TenantDelete.SetNull)));
            migrationBuilder.Sql(TenancySql.AddForeignKey(new("repair_schedule_entries", "repair_id", "repairs", TenantDelete.Cascade)));
            migrationBuilder.Sql(EnableFor("repair_schedule_entries"));
            migrationBuilder.Sql(MoveVisitsBackSql);

            migrationBuilder.DropCheckConstraint(name: "ck_appointments_type", table: "appointments");
            migrationBuilder.DropForeignKey(name: "fk_appointments_repairs_repair_id", table: "appointments");
            migrationBuilder.DropForeignKey(name: "fk_appointments_day_slots_slot", table: "appointments");
            migrationBuilder.DropForeignKey(name: "fk_appointments_quotes_quote_id", table: "appointments");
            migrationBuilder.DropForeignKey(name: "fk_appointment_installers_appointments_appointment_id", table: "appointment_installers");
            migrationBuilder.DropForeignKey(name: "fk_appointment_installers_installers_installer_id", table: "appointment_installers");
            migrationBuilder.DropPrimaryKey(name: "pk_appointment_installers", table: "appointment_installers");
            migrationBuilder.DropPrimaryKey(name: "pk_appointments", table: "appointments");
            // Its index and composite key go with the column.
            migrationBuilder.DropColumn(name: "repair_id", table: "appointments");
            migrationBuilder.DropColumn(name: "type", table: "appointments");

            migrationBuilder.RenameTable(name: "appointments", newName: "scheduled_installations");
            migrationBuilder.RenameIndex(
                name: "ix_appointments_tenant_id_store_id", table: "scheduled_installations", newName: "ix_scheduled_installations_tenant_id_store_id");
            migrationBuilder.RenameIndex(
                name: "ix_appointments_tenant_id_date_id", table: "scheduled_installations", newName: "ix_scheduled_installations_tenant_id_date_id");
            migrationBuilder.RenameIndex(name: "ix_appointments_slot", table: "scheduled_installations", newName: "ix_scheduled_installations_slot");
            migrationBuilder.RenameIndex(
                name: "ix_appointments_quote_id", table: "scheduled_installations", newName: "ix_scheduled_installations_quote_id");

            migrationBuilder.RenameTable(name: "appointment_installers", newName: "installation_installers");
            migrationBuilder.RenameColumn(name: "appointment_id", table: "installation_installers", newName: "scheduled_installation_id");
            migrationBuilder.RenameIndex(
                name: "ix_appointment_installers_installer_id", table: "installation_installers", newName: "ix_installation_installers_installer_id");
            migrationBuilder.Sql(RenameDownSql);

            // Every row left is an installation, which has both (ck_appointments_type).
            migrationBuilder.Sql("ALTER TABLE public.scheduled_installations ALTER COLUMN slot SET NOT NULL, ALTER COLUMN quote_id SET NOT NULL;");

            migrationBuilder.AddPrimaryKey(name: "pk_scheduled_installations", table: "scheduled_installations", column: "id");
            migrationBuilder.AddPrimaryKey(
                name: "pk_installation_installers", table: "installation_installers", columns: new[] { "scheduled_installation_id", "installer_id" });

            migrationBuilder.AddForeignKey(
                name: "fk_installation_installers_installers_installer_id",
                table: "installation_installers",
                column: "installer_id",
                principalTable: "installers",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_installation_installers_scheduled_installations_scheduled_i",
                table: "installation_installers",
                column: "scheduled_installation_id",
                principalTable: "scheduled_installations",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "fk_scheduled_installations_day_slots_slot",
                table: "scheduled_installations",
                column: "slot",
                principalTable: "day_slots",
                principalColumn: "code",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "fk_scheduled_installations_quotes_quote_id",
                table: "scheduled_installations",
                column: "quote_id",
                principalTable: "quotes",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            var policies = new StringBuilder();
            TenancySql.AppendPolicies(policies, "scheduled_installations", TenantPolicyShape.StoreRecord);
            TenancySql.AppendPolicies(
                policies, "installation_installers", TenantPolicyShape.Child, "scheduled_installations", "scheduled_installation_id");
            TenancySql.AppendPolicies(policies, "repair_schedule_entries", TenantPolicyShape.Child, "repairs", "repair_id");
            migrationBuilder.Sql(OnSupabaseOnly(policies.ToString()));
        }
    }
}
