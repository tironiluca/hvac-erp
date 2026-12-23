using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using HvacErp.Application.Common;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Infrastructure;

/// <summary>
/// The Appointments migration on a database with installations and repair visits: nothing is lost on the
/// way in or out, and the previous release, which knows only the old tables, goes on reading and writing.
/// Runs only when <c>POSTGRES_TEST_CONNECTION</c> is set.
/// </summary>
public class AppointmentsMigrationPostgresTests : IAsyncLifetime
{
    private const string Before = "20261222202342_BackgroundJobs";
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");

    private readonly AppDbContext _db = new(new DbContextOptionsBuilder<AppDbContext>()
        .UseNpgsql($"{Server};Database=hvac_erp_appt_{Guid.NewGuid():N}")
        .UseSnakeCaseNamingConvention()
        .Options, FixedTenantContext.System);

    // What the previous release reads, in its own words. A visit's id is not among it: the visits get new ones.
    private const string Installations = """
        SELECT string_agg(concat_ws(':', s.id, s.tenant_id, s.store_id, s.quote_id, s.date::date, s.slot, s.notes, s.report_pdf_path, s.concurrency_token,
            (SELECT string_agg(i.name, '+' ORDER BY i.name) FROM installation_installers a JOIN installers i ON i.id = a.installer_id
             WHERE a.scheduled_installation_id = s.id)), ' | ' ORDER BY s.id) AS "Value" FROM scheduled_installations s
        """;
    private const string Visits = """
        SELECT string_agg(concat_ws(':', v.tenant_id, v.repair_id, v.date::date, coalesce(i.name, 'nobody'), v.notes), ' | ' ORDER BY v.repair_id, v.date) AS "Value"
        FROM repair_schedule_entries v LEFT JOIN installers i ON i.id = v.installer_id
        """;

    public async Task InitializeAsync()
    {
        if (Server is null) return;

        await _db.GetService<IMigrator>().MigrateAsync(Before);
        await _db.Database.ExecuteSqlRawAsync("""
            INSERT INTO stores (id, tenant_id, name, is_active, created_at) VALUES (2, 1, 'North', true, now());
            INSERT INTO installers (id, tenant_id, name, active) VALUES (1, 1, 'Mario', true), (2, 1, 'Luigi', true);
            INSERT INTO clients (id, tenant_id, code, full_name) VALUES (1, 1, 'C1', 'Client');
            INSERT INTO quotes (id, tenant_id, store_id, number, version, revision, client_id, department, created_at, predisposed, vat,
                manual_discount, machines_price, installation_price, rounding, final_price, current_status)
            SELECT n, 1, n, n, 1, 0, 1, 'Store', now(), false, 'Standard22', 0, 0, 0, 0, 0, 'Confirmed' FROM generate_series(1, 2) n;
            INSERT INTO repairs (id, tenant_id, store_id, type, status, client_id, description, urgent, predisposed, all_inclusive, unit_count, split_count, rounding, inserted_at)
            SELECT n, 1, n, 'Repair', 'New', 1, 'Leak', false, false, false, 1, 1, 0, now() FROM generate_series(1, 2) n;
            INSERT INTO scheduled_installations (tenant_id, store_id, quote_id, date, slot, notes, report_pdf_path, concurrency_token)
            VALUES (1, 1, 1, '2026-07-01', 'Morning', 'Ladder', 'installations/1/installation-1.pdf', gen_random_uuid()),
                   (1, 2, 2, '2026-07-02', 'FullDay', NULL, NULL, gen_random_uuid());
            INSERT INTO installation_installers (tenant_id, scheduled_installation_id, installer_id) VALUES (1, 1, 1), (1, 1, 2), (1, 2, 2);
            INSERT INTO repair_schedule_entries (tenant_id, repair_id, installer_id, date, notes)
            VALUES (1, 1, 1, '2026-07-03', 'First visit'), (1, 1, NULL, '2026-07-04', NULL), (1, 2, 2, '2026-07-05', 'Bring gas');
            """);
    }

    public async Task DisposeAsync()
    {
        if (Server is not null)
        {
            await _db.Database.EnsureDeletedAsync();
        }
        await _db.DisposeAsync();
    }

    [Fact]
    public async Task Moves_installations_and_visits_into_one_table_and_back()
    {
        if (Server is null) return;
        var (schema, installations, visits) = (await SchemaAsync(), await Value<string>(Installations), await Value<string>(Visits));

        await _db.Database.MigrateAsync();

        // An installation keeps its id, which its PDF path and links name; a visit gets one nothing had before.
        Assert.Equal("Installation:1:1,Installation:2:2,Repair:4:1,Repair:5:1,Repair:6:2", await Value<string>("""
            SELECT string_agg(concat_ws(':', type, id, store_id), ',' ORDER BY id) AS "Value" FROM appointments
            """));
        var loaded = await _db.RepairScheduleEntries.Include(v => v.Installers).ThenInclude(i => i.Installer).OrderBy(v => v.Date).ToListAsync();
        Assert.Equal(["Mario", null, "Luigi"], loaded.Select(v => v.Installers.SingleOrDefault()?.Installer.Name));
        Assert.All(loaded, v => Assert.Null(v.Slot));
        Assert.Equal(3, loaded.Select(v => v.ConcurrencyToken).Distinct().Count());
        // The old names say the same as before.
        Assert.Equal(installations, await Value<string>(Installations));
        Assert.Equal(visits, await Value<string>(Visits));

        // What the new release writes is taken back too.
        _db.RepairScheduleEntries.Add(new RepairScheduleEntry
        {
            TenantId = 1, StoreId = 2, RepairId = 2, Date = new DateTime(2026, 7, 6), Notes = "New", Installers = [new AppointmentInstaller { TenantId = 1, InstallerId = 1 }],
        });
        await _db.SaveChangesAsync();
        await _db.GetService<IMigrator>().MigrateAsync(Before);

        Assert.Equal(schema, await SchemaAsync());
        Assert.Equal(installations, await Value<string>(Installations));
        Assert.Equal($"{visits} | 1:2:2026-07-06:Mario:New", await Value<string>(Visits));

        // And forward again, on the rolled-back schema.
        await _db.Database.MigrateAsync();
        Assert.Equal(6, await _db.Appointments.CountAsync());
    }

    [Fact]
    public async Task Moves_a_database_with_no_visits_without_skipping_an_id()
    {
        if (Server is null) return;
        await _db.Database.ExecuteSqlRawAsync("DELETE FROM repair_schedule_entries");

        await _db.Database.MigrateAsync();
        var next = new ScheduledInstallation { TenantId = 1, StoreId = 1, QuoteId = 1, Date = new DateTime(2026, 7, 7), Slot = DaySlotCodes.Morning };
        _db.Add(next);
        await _db.SaveChangesAsync();

        Assert.Equal(3, next.Id);
    }

    /// <summary>The statements the previous release sends, as Entity Framework writes them.</summary>
    [Fact]
    public async Task The_previous_release_goes_on_writing_through_the_old_names()
    {
        if (Server is null) return;
        await _db.Database.MigrateAsync();

        // Planning, moving and removing an installation; a stale token still finds nothing to change.
        var id = await Written("""
            INSERT INTO scheduled_installations (concurrency_token, date, quote_id, slot, store_id, tenant_id)
            VALUES (gen_random_uuid(), '2026-08-01', 1, 'Morning', 1, 1) RETURNING id
            """);
        Assert.Equal(1, await Run($"INSERT INTO installation_installers (installer_id, scheduled_installation_id, tenant_id) VALUES (1, {id}, 1)"));
        var planned = await _db.ScheduledInstallations.AsNoTracking().Include(s => s.Installers).SingleAsync(s => s.Id == id);
        Assert.Equal((DaySlotCodes.Morning, 1), (planned.Slot, planned.Installers.Single().InstallerId));
        Assert.Equal(0, await Run($"UPDATE scheduled_installations SET slot = 'Afternoon' WHERE id = {id} AND concurrency_token = gen_random_uuid()"));
        Assert.Equal(1, await Run($"UPDATE scheduled_installations SET slot = 'Afternoon' WHERE id = {id} AND concurrency_token = '{planned.ConcurrencyToken}'"));
        Assert.Equal(1, await Run($"DELETE FROM installation_installers WHERE installer_id = 1 AND scheduled_installation_id = {id}"));
        Assert.Equal(1, await Run($"DELETE FROM scheduled_installations WHERE id = {id}"));

        // The same for a visit, which takes its store from the repair. Neither name reaches the other's rows.
        var visit = await Written("""
            INSERT INTO repair_schedule_entries (date, installer_id, notes, repair_id, tenant_id) VALUES ('2026-08-02', 1, 'AM', 2, 1) RETURNING id
            """);
        Assert.Equal("Repair:2:AM:1", await Stored(visit));
        Assert.Equal(1, await Run($"UPDATE repair_schedule_entries SET installer_id = 2, notes = 'PM' WHERE id = {visit}"));
        Assert.Equal("Repair:2:PM:2", await Stored(visit));
        Assert.Equal(1, await Run($"UPDATE repair_schedule_entries SET installer_id = NULL WHERE id = {visit}"));
        Assert.Equal("Repair:2:PM", await Stored(visit));
        Assert.Equal(0, await Run($"DELETE FROM scheduled_installations WHERE id = {visit}"));
        Assert.Equal(0, await Run("DELETE FROM repair_schedule_entries WHERE id = 1"));
        Assert.Equal(1, await Run($"DELETE FROM repair_schedule_entries WHERE id = {visit}"));
        Assert.Equal(5, await _db.Appointments.CountAsync());

        // Deleting a repair still takes its visits with it.
        await Run("DELETE FROM repairs WHERE id = 1");
        Assert.Equal("1:2:2026-07-05:Luigi:Bring gas", await Value<string>(Visits));
    }

    // The values interpolated into SQL in this file are ids and tokens the test database made itself.
#pragma warning disable EF1002
    private Task<int> Run(string sql) => _db.Database.ExecuteSqlRawAsync(sql);

    private async Task<T> Value<T>(string sql) => (await _db.Database.SqlQueryRaw<T>(sql).ToListAsync()).Single();
#pragma warning restore EF1002

    private Task<int> Written(string insert) => Value<int>($"{insert} AS \"Value\"");

    private Task<string> Stored(int id) => Value<string>($"""
        SELECT concat_ws(':', a.type, a.store_id, a.notes, i.installer_id) AS "Value"
        FROM appointments a LEFT JOIN appointment_installers i ON i.appointment_id = a.id WHERE a.id = {id}
        """);

    /// <summary>Every column, constraint, index, sequence, view and function: a rollback leaves them as they were.</summary>
    private Task<string> SchemaAsync() => Value<string>("""
        SELECT string_agg(line, E'\n' ORDER BY line) AS "Value" FROM (
            SELECT concat_ws(' ', 'column', table_name, column_name, data_type, character_maximum_length, is_nullable, column_default, is_identity) AS line
            FROM information_schema.columns WHERE table_schema = 'public'
            UNION ALL SELECT concat_ws(' ', 'constraint', conrelid::regclass, conname, pg_get_constraintdef(oid)) FROM pg_constraint WHERE connamespace = 'public'::regnamespace
            UNION ALL SELECT 'index ' || indexdef FROM pg_indexes WHERE schemaname = 'public'
            UNION ALL SELECT concat_ws(' ', 'relation', relname, relkind, relrowsecurity) FROM pg_class WHERE relnamespace = 'public'::regnamespace
            UNION ALL SELECT 'function ' || proname FROM pg_proc WHERE pronamespace = 'public'::regnamespace) s
        """);
}
