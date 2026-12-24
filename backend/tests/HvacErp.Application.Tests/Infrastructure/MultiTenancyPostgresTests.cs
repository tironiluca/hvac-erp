using System.Data;
using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using HvacErp.Application.Common;
using HvacErp.Application.Tests.Support;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Infrastructure;

// The only values interpolated into SQL in this file are GUIDs the tests generate themselves.
#pragma warning disable EF1002

/// <summary>
/// What only a real Postgres can prove about multi-tenancy: the migration moves an existing
/// single-company database and rolls back, the composite foreign keys reject cross-tenant
/// references, and the row-level-security policies isolate tenants and stores. Runs only when
/// <c>POSTGRES_TEST_CONNECTION</c> points at a server whose user may create databases and roles.
/// </summary>
public class MultiTenancyPostgresTests
{
    private const string BeforeMultiTenancy = "20261109174501_ErpIntegration";
    private const string MultiTenancyMigration = "20261110113213_MultiTenancy";
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");

    private static readonly Guid Admin = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid Sales = Guid.Parse("00000000-0000-0000-0000-0000000000a2");

    private static AppDbContext Open(string database, ITenantContext? tenant = null) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database={database}")
            .UseSnakeCaseNamingConvention()
            .Options, tenant ?? TestDb.DefaultTenant);

    [Fact]
    public async Task Migration_moves_a_single_company_database_to_the_default_tenant_and_rolls_back()
    {
        if (Server is null) return;

        await using var db = Open($"hvac_erp_mt_{Guid.NewGuid():N}");
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync(BeforeMultiTenancy);

            await db.Database.ExecuteSqlRawAsync($"""
                UPDATE portal_brandings SET portal_title = 'Demo Company';
                INSERT INTO installers (name) VALUES ('Luca');
                INSERT INTO users (id, email, display_name, role, installer_id, created_at)
                SELECT '{Admin}', 'admin@example.com', 'Admin', 'Admin', id, now() FROM installers;
                INSERT INTO users (id, email, display_name, role, created_at)
                VALUES ('{Sales}', 'sales@example.com', 'Sales', 'Sales', now());
                INSERT INTO clients (code, full_name) VALUES ('C1', 'Existing client');
                INSERT INTO quotes (number, version, revision, client_id, department, created_at, predisposed, vat,
                    manual_discount, machines_price, installation_price, rounding, final_price, current_status)
                SELECT 7, 1, 0, id, 'Store', now(), false, 'Standard22', 0, 0, 0, 0, 0, 'Draft' FROM clients;
                INSERT INTO quote_status_events (quote_id, status, occurred_at) SELECT id, 'Draft', now() FROM quotes;
                """);

            await db.Database.MigrateAsync();

            // Existing rows belong to tenant 1 / store 1, named after the deployment's portal title.
            Assert.Equal("Demo Company", await Scalar<string>(db, "SELECT name FROM tenants WHERE id = 1"));
            Assert.Equal(1L, await Scalar<long>(db, "SELECT count(*) FROM stores WHERE id = 1 AND tenant_id = 1"));
            Assert.Equal("1/1", await Scalar<string>(db, "SELECT tenant_id || '/' || store_id FROM quotes"));
            Assert.Equal(0L, await Scalar<long>(db, """
                SELECT (SELECT count(*) FROM clients WHERE tenant_id <> 1) + (SELECT count(*) FROM quote_status_events WHERE tenant_id <> 1)
                     + (SELECT count(*) FROM pdf_templates WHERE tenant_id <> 1) + (SELECT count(*) FROM incentive_schemes WHERE tenant_id <> 1)
                """));

            // Roles moved into memberships of the default tenant; the Admin runs the platform.
            Assert.Equal("Admin:t:t:t,Sales:t:f:f", await Scalar<string>(db, """
                SELECT string_agg(concat_ws(':', m.role, m.all_stores, m.installer_id IS NOT NULL, u.is_platform_admin), ',' ORDER BY m.role)
                FROM tenant_memberships m JOIN users u ON u.id = m.user_id
                """));
            Assert.Equal(0L, await Scalar<long>(db,
                "SELECT count(*) FROM information_schema.columns WHERE table_name = 'users' AND column_name IN ('role', 'installer_id')"));

            // A second tenant: codes and quote numbers are free again, references across are not.
            await db.Database.ExecuteSqlRawAsync("""
                INSERT INTO tenants (name, is_active, created_at) VALUES ('Second', true, now());
                INSERT INTO stores (tenant_id, name, is_active, created_at) SELECT id, 'Second main', true, now() FROM tenants WHERE name = 'Second';
                INSERT INTO clients (tenant_id, code, full_name) SELECT id, 'C1', 'Same code, other company' FROM tenants WHERE name = 'Second';
                INSERT INTO quotes (tenant_id, store_id, number, version, revision, client_id, department, created_at, predisposed, vat,
                    manual_discount, machines_price, installation_price, rounding, final_price, current_status)
                SELECT c.tenant_id, s.id, 7, 1, 0, c.id, 'Store', now(), false, 'Standard22', 0, 0, 0, 0, 0, 'Draft'
                FROM clients c JOIN stores s ON s.tenant_id = c.tenant_id WHERE c.tenant_id <> 1;
                """);

            await AssertRejected(db, PostgresErrorCodes.ForeignKeyViolation, "fk_quotes_client_id_tenant", """
                INSERT INTO quotes (tenant_id, store_id, number, version, revision, client_id, department, created_at, predisposed, vat,
                    manual_discount, machines_price, installation_price, rounding, final_price, current_status)
                SELECT 1, 1, 8, 1, 0, id, 'Store', now(), false, 'Standard22', 0, 0, 0, 0, 0, 'Draft' FROM clients WHERE tenant_id <> 1
                """);
            await AssertRejected(db, PostgresErrorCodes.ForeignKeyViolation, "fk_quotes_store",
                "UPDATE quotes SET store_id = (SELECT id FROM stores WHERE tenant_id <> 1), number = 99 WHERE tenant_id = 1");
            await AssertRejected(db, PostgresErrorCodes.UniqueViolation, "ix_clients_tenant_id_code",
                "INSERT INTO clients (tenant_id, code, full_name) VALUES (1, 'C1', 'Duplicate in the same company')");
            // No default owner: a row that does not say whose it is cannot be inserted.
            await AssertRejected(db, PostgresErrorCodes.NotNullViolation, "tenant_id",
                "INSERT INTO clients (code, full_name) VALUES ('C2', 'Ownerless')");

            // The composite keys follow the ordinary ones: SET NULL clears only the id, CASCADE still cascades.
            await db.Database.ExecuteSqlRawAsync("DELETE FROM installers");
            Assert.Equal("1:t", await Scalar<string>(db,
                $"SELECT concat_ws(':', tenant_id, installer_id IS NULL) FROM tenant_memberships WHERE user_id = '{Admin}'"));
            await db.Database.ExecuteSqlRawAsync("DELETE FROM quotes WHERE tenant_id = 1");
            Assert.Equal(0L, await Scalar<long>(db, "SELECT count(*) FROM quote_status_events"));

            // Rolling back would merge two companies: refused until only one is left.
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync(BeforeMultiTenancy));
            Assert.Contains("more than one tenant", refused.MessageText);

            await db.Database.ExecuteSqlRawAsync("""
                DELETE FROM quotes WHERE tenant_id <> 1; DELETE FROM clients WHERE tenant_id <> 1;
                DELETE FROM stores WHERE tenant_id <> 1; DELETE FROM tenants WHERE id <> 1;
                """);
            await migrator.MigrateAsync(BeforeMultiTenancy);

            Assert.Equal("Admin,Sales", await Scalar<string>(db, "SELECT string_agg(role, ',' ORDER BY role) FROM users"));
            Assert.Equal(0L, await Scalar<long>(db,
                "SELECT count(*) FROM information_schema.columns WHERE table_schema = 'public' AND column_name IN ('tenant_id', 'store_id')"));
            Assert.Equal(0L, await Scalar<long>(db,
                "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'public' AND table_name IN ('tenants', 'stores', 'tenant_memberships', 'store_access')"));

            // And forward again, on the rolled-back schema.
            await db.Database.MigrateAsync();
            Assert.Equal(2L, await Scalar<long>(db, "SELECT count(*) FROM tenant_memberships"));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    /// <summary>
    /// PrivateDocumentStorage: stored public URLs become bucket paths; the rollback needs the prefix
    /// back and refuses to guess it.
    /// </summary>
    [Fact]
    public async Task Stored_document_urls_become_paths_and_roll_back_only_with_their_prefix()
    {
        if (Server is null) return;

        const string publicBase = "https://project.supabase.co/storage/v1/object/public/documents";
        await using var db = Open($"hvac_erp_st_{Guid.NewGuid():N}");
        try
        {
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261110113213_MultiTenancy");

            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO clients (tenant_id, code, full_name) VALUES (1, 'C1', 'Client');
                INSERT INTO quotes (tenant_id, store_id, number, version, revision, client_id, department, created_at, predisposed, vat,
                    manual_discount, machines_price, installation_price, rounding, final_price, current_status, pdf_url)
                SELECT 1, 1, n, 1, 0, c.id, 'Store', now(), false, 'Standard22', 0, 0, 0, 0, 0, 'Confirmed',
                    CASE n WHEN 1 THEN '{publicBase}/quotes/1/preventivo-1-v1r0.pdf' WHEN 2 THEN 'https://example.com/demo/quote.pdf' END
                FROM clients c, generate_series(1, 3) AS n;
                INSERT INTO quote_attachments (tenant_id, quote_id, file_name, file_url, uploaded_at)
                SELECT 1, id, 'site photo.jpg', '{publicBase}/quotes/1/attachments/abc-site-photo.jpg', now() FROM quotes WHERE number = 1;
                INSERT INTO repairs (tenant_id, store_id, type, status, client_id, description, urgent, predisposed, all_inclusive,
                    unit_count, split_count, rounding, inserted_at, pdf_url)
                SELECT 1, 1, 'Repair', 'New', id, 'Leak', false, false, false, 1, 1, 0, now(), '{publicBase}/repairs/1/riparazione-1.pdf' FROM clients;
                INSERT INTO scheduled_installations (tenant_id, store_id, quote_id, date, slot, concurrency_token, report_pdf_url)
                SELECT 1, 1, id, now(), 'Morning', gen_random_uuid(), '{publicBase}/installations/1/installazione-1.pdf' FROM quotes WHERE number = 1;
                """);

            await db.Database.MigrateAsync();

            Assert.Equal("quotes/1/preventivo-1-v1r0.pdf|https://example.com/demo/quote.pdf|", await Scalar<string>(db,
                "SELECT string_agg(coalesce(pdf_path, ''), '|' ORDER BY number) FROM quotes"));
            Assert.Equal("quotes/1/attachments/abc-site-photo.jpg", await Scalar<string>(db, "SELECT file_path FROM quote_attachments"));
            Assert.Equal("repairs/1/riparazione-1.pdf", await Scalar<string>(db, "SELECT pdf_path FROM repairs"));
            Assert.Equal("installations/1/installazione-1.pdf", await Scalar<string>(db, "SELECT report_pdf_path FROM scheduled_installations"));

            // Rolling back without the prefix would store broken links: refused, nothing changed.
            var refused = await Assert.ThrowsAsync<PostgresException>(() => migrator.MigrateAsync("20261110113213_MultiTenancy"));
            Assert.Contains("hvac.storage_public_base", refused.MessageText);
            Assert.Equal("repairs/1/riparazione-1.pdf", await Scalar<string>(db, "SELECT pdf_path FROM repairs"));

            // With the prefix (set on the session the migrator runs in) the URLs come back as they were.
            await db.Database.OpenConnectionAsync();
            await db.Database.ExecuteSqlRawAsync($"SET hvac.storage_public_base = '{publicBase}/'");
            await migrator.MigrateAsync("20261110113213_MultiTenancy");

            Assert.Equal($"{publicBase}/quotes/1/preventivo-1-v1r0.pdf|https://example.com/demo/quote.pdf|", await Scalar<string>(db,
                "SELECT string_agg(coalesce(pdf_url, ''), '|' ORDER BY number) FROM quotes"));
            Assert.Equal($"{publicBase}/quotes/1/attachments/abc-site-photo.jpg", await Scalar<string>(db, "SELECT file_url FROM quote_attachments"));
            Assert.Equal($"{publicBase}/installations/1/installazione-1.pdf", await Scalar<string>(db, "SELECT report_pdf_url FROM scheduled_installations"));
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
            await db.Database.EnsureDeletedAsync();
        }
    }

    /// <summary>
    /// The policies exist only where Supabase's <c>auth</c> schema and <c>authenticated</c> role do, so
    /// the scratch database gets stand-ins for both before migrating, and each query then runs as
    /// <c>authenticated</c> with the caller's id in <c>request.jwt.claim.sub</c> — the way the Data API
    /// runs it.
    /// </summary>
    [Fact]
    public async Task Row_level_security_isolates_tenants_and_stores()
    {
        if (Server is null) return;

        var alfaAdmin = Guid.NewGuid();   // tenant 1, Admin, every store
        var alfaClerk = Guid.NewGuid();   // tenant 1, Sales, store 1 only
        var alfaStock = Guid.NewGuid();   // tenant 1, Warehouse, every store
        var betaSales = Guid.NewGuid();   // tenant 2, Sales
        var stranger = Guid.NewGuid();    // signed in, no membership
        var disabled = Guid.NewGuid();    // tenant 1 Admin, profile disabled

        await using var db = Open($"hvac_erp_rls_{Guid.NewGuid():N}", FixedTenantContext.System);
        try
        {
            await CreateDatabaseWithSupabaseStandInsAsync(db);
            await db.Database.MigrateAsync();

            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO tenants (id, name, is_active, created_at) VALUES (2, 'Beta', true, now());
                INSERT INTO stores (id, tenant_id, name, is_active, created_at) VALUES (2, 1, 'Alfa north', true, now()), (3, 2, 'Beta', true, now());
                INSERT INTO users (id, email, display_name, created_at, is_active) VALUES
                    ('{alfaAdmin}', 'a@x', 'a', now(), true), ('{alfaClerk}', 'c@x', 'c', now(), true), ('{alfaStock}', 'w@x', 'w', now(), true),
                    ('{betaSales}', 'b@x', 'b', now(), true), ('{stranger}', 's@x', 's', now(), true), ('{disabled}', 'd@x', 'd', now(), false);
                INSERT INTO tenant_memberships (tenant_id, user_id, role, all_stores, created_at) VALUES
                    (1, '{alfaAdmin}', 'Admin', true, now()), (1, '{alfaClerk}', 'Sales', false, now()), (1, '{alfaStock}', 'Warehouse', true, now()),
                    (2, '{betaSales}', 'Sales', true, now()), (1, '{disabled}', 'Admin', true, now());
                INSERT INTO store_access (tenant_membership_id, store_id, tenant_id)
                SELECT id, 1, 1 FROM tenant_memberships WHERE user_id = '{alfaClerk}';
                INSERT INTO clients (tenant_id, code, full_name) VALUES (1, 'C1', 'Alfa client'), (2, 'C1', 'Beta client');
                INSERT INTO client_former_codes (tenant_id, client_id, code, merged_at) SELECT tenant_id, id, 'OLD', now() FROM clients;
                INSERT INTO quotes (tenant_id, store_id, number, version, revision, client_id, department, created_at, predisposed, vat,
                    manual_discount, machines_price, installation_price, rounding, final_price, current_status)
                SELECT c.tenant_id, s.id, 1, 1, 0, c.id, 'Store', now(), false, 'Standard22', 0, 0, 0, 0, 0, 'Draft'
                FROM clients c JOIN stores s ON s.tenant_id = c.tenant_id;
                INSERT INTO quote_status_events (tenant_id, quote_id, status, occurred_at) SELECT tenant_id, id, 'Draft', now() FROM quotes;
                INSERT INTO quote_follow_ups (tenant_id, quote_id, due_date, created_at) SELECT tenant_id, id, now(), now() FROM quotes;
                INSERT INTO installers (tenant_id, name, active) VALUES (1, 'Mario', true), (2, 'Bruno', true);
                INSERT INTO days_off (tenant_id, installer_id, first_day, last_day, every_year, updated_at)
                SELECT tenant_id, id, now(), now(), false, now() FROM installers;
                INSERT INTO installation_times (tenant_id, outdoor_unit_hours, indoor_unit_hours, air_outlet_hours, hours_per_day, updated_at)
                SELECT id, 2, 3, 1, 8, now() FROM tenants;
                INSERT INTO attention_limits (tenant_id, idle_quote_days, quote_days, appointment_days, stalled_export_hours, updated_at)
                SELECT id, 30, 180, 60, 24, now() FROM tenants;
                INSERT INTO appointments (tenant_id, store_id, type, quote_id, date, slot, concurrency_token)
                SELECT tenant_id, store_id, 'Installation', id, now(), 'Morning', gen_random_uuid() FROM quotes;
                INSERT INTO appointment_installers (tenant_id, appointment_id, installer_id)
                SELECT a.tenant_id, a.id, i.id FROM appointments a JOIN installers i ON i.tenant_id = a.tenant_id;
                INSERT INTO f_gas_records (tenant_id, store_id, quote_id, gas_type, kilograms_of_gas, is_refill, has_extra_charge, recorded_at)
                SELECT tenant_id, store_id, id, 'R32', 1.2, false, false, now() FROM quotes;
                INSERT INTO f_gas_record_voids (tenant_id, f_gas_record_id, reason, voided_at) SELECT tenant_id, id, 'Wrong gas', now() FROM f_gas_records WHERE store_id = 2;
                INSERT INTO product_price_lists (id, tenant_id, description, vat, markup, initial_discount, transport_fee, waste_disposal_fee, deposit_fee, covers_external_code)
                VALUES (901, 1, 'Alfa', 22, 0, 0, 0, 0, 0, false), (902, 2, 'Beta', 22, 0, 0, 0, 0, 0, false);
                INSERT INTO products (tenant_id, price_list_id, brand, model, price, extra_price, stock, is_hydronic, wifi, active)
                SELECT tenant_id, id, 'Acme', 'A1', 100, 0, 0, false, false, true FROM product_price_lists WHERE id IN (901, 902);
                INSERT INTO product_prices (tenant_id, product_id, valid_from, price, extra_price) SELECT tenant_id, id, now(), price, extra_price FROM products;
                INSERT INTO outdoor_unit_matrices (tenant_id, product_id, updated_at) SELECT tenant_id, id, now() FROM products;
                INSERT INTO matrix_indoor_units (tenant_id, matrix_id, product_id) SELECT tenant_id, id, product_id FROM outdoor_unit_matrices;
                INSERT INTO matrix_combinations (tenant_id, matrix_id, sizes) SELECT tenant_id, id, '25+35' FROM outdoor_unit_matrices;
                """);

            // Tenants: each side sees its own company and nothing of the other.
            Assert.Equal("Alfa client", await As<string>(db, alfaAdmin, "SELECT string_agg(full_name, ',') FROM clients"));
            Assert.Equal("Beta client", await As<string>(db, betaSales, "SELECT string_agg(full_name, ',') FROM clients"));
            Assert.Equal(2L, await As<long>(db, alfaAdmin, "SELECT count(*) FROM quotes"));
            Assert.Equal(1L, await As<long>(db, betaSales, "SELECT count(*) FROM quotes"));
            Assert.Equal(1L, await As<long>(db, betaSales, "SELECT count(*) FROM tenants"));
            Assert.Equal(1L, await As<long>(db, betaSales, "SELECT count(*) FROM tenant_memberships"));

            // Stores: the clerk of store 1 sees its quote and that quote's history, not store 2's.
            Assert.Equal("1", await As<string>(db, alfaClerk, "SELECT string_agg(store_id::text, ',') FROM quotes"));
            Assert.Equal(1L, await As<long>(db, alfaClerk, "SELECT count(*) FROM quote_status_events"));
            Assert.Equal(1L, await As<long>(db, alfaClerk, "SELECT count(*) FROM quote_follow_ups"));
            Assert.Equal(2L, await As<long>(db, alfaAdmin, "SELECT count(*) FROM quote_follow_ups"));
            Assert.Equal(1L, await As<long>(db, alfaClerk, "SELECT count(*) FROM clients")); // clients are the tenant's
            // Appointments too, and the views the previous release reads them through (they run as whoever asks).
            foreach (var table in new[] { "appointments", "appointment_installers", "scheduled_installations", "installation_installers" })
            {
                Assert.Equal(1L, await As<long>(db, alfaClerk, $"SELECT count(*) FROM {table}"));
                Assert.Equal(2L, await As<long>(db, alfaAdmin, $"SELECT count(*) FROM {table}"));
                Assert.Equal(0L, await As<long>(db, stranger, $"SELECT count(*) FROM {table}"));
            }
            Assert.Equal(1L, await As<long>(db, alfaStock, "SELECT count(*) FROM days_off")); // every store plans around the company's
            Assert.Equal(0L, await As<long>(db, stranger, "SELECT count(*) FROM days_off"));
            Assert.Equal(1L, await As<long>(db, alfaAdmin, "SELECT count(*) FROM product_prices"));
            Assert.Equal(0L, await As<long>(db, alfaClerk, "SELECT count(*) FROM product_prices")); // the Admin's history

            // No membership, or a disabled profile: nothing, not even the shared lookups.
            foreach (var nobody in new[] { stranger, disabled })
            {
                Assert.Equal(0L, await As<long>(db, nobody, """
                    SELECT (SELECT count(*) FROM clients) + (SELECT count(*) FROM quotes) + (SELECT count(*) FROM products)
                         + (SELECT count(*) FROM vat_options) + (SELECT count(*) FROM tenants) + (SELECT count(*) FROM portal_brandings)
                         + (SELECT count(*) FROM tenant_memberships WHERE user_id <> auth.uid())
                    """));
            }
            Assert.Equal(1L, await As<long>(db, stranger, "SELECT count(*) FROM users")); // their own profile only

            // Writes: none across tenants, none above the role, none into a store one does not work in.
            Assert.Equal(0, await ExecuteAs(db, betaSales, "UPDATE clients SET full_name = 'changed' WHERE tenant_id = 1"));
            await AssertDeniedAs(db, betaSales, "INSERT INTO clients (tenant_id, code, full_name) VALUES (1, 'X', 'intruder')");
            await AssertDeniedAs(db, betaSales, $"INSERT INTO tenant_memberships (tenant_id, user_id, role, all_stores, created_at) VALUES (1, '{betaSales}', 'Admin', true, now())");
            Assert.Equal(0, await ExecuteAs(db, betaSales, $"UPDATE users SET is_platform_admin = true WHERE id = '{betaSales}'"));
            await AssertDeniedAs(db, alfaStock, "INSERT INTO clients (tenant_id, code, full_name) VALUES (1, 'W', 'by the warehouse')");
            Assert.Equal(0, await ExecuteAs(db, alfaClerk, "UPDATE quotes SET manual_discount = 1 WHERE store_id = 2"));
            Assert.Equal(1, await ExecuteAs(db, alfaClerk, "UPDATE quotes SET manual_discount = 1 WHERE store_id = 1"));
            Assert.Equal(1, await ExecuteAs(db, alfaClerk, "UPDATE quote_follow_ups SET done_at = now()")); // of their own store only
            Assert.Equal(0, await ExecuteAs(db, alfaStock, "UPDATE quote_follow_ups SET done_at = now()"));
            // Not even the table's owner can hang a follow-up on another company's quote.
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                "INSERT INTO quote_follow_ups (tenant_id, quote_id, due_date, created_at) SELECT 2, id, now(), now() FROM quotes WHERE tenant_id = 1"));
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                "INSERT INTO product_prices (tenant_id, product_id, valid_from, price, extra_price) SELECT 2, id, now(), 1, 0 FROM products WHERE tenant_id = 1"));
            // Nor book another company's installer.
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("""
                INSERT INTO appointment_installers (tenant_id, appointment_id, installer_id)
                SELECT 1, a.id, i.id FROM appointments a, installers i WHERE a.tenant_id = 1 AND i.tenant_id = 2
                """));
            Assert.Equal(0, await ExecuteAs(db, alfaClerk, "UPDATE scheduled_installations SET notes = 'changed' WHERE store_id = 2"));
            Assert.Equal(1, await ExecuteAs(db, alfaClerk, "UPDATE scheduled_installations SET notes = 'changed'"));
            Assert.Equal(0, await ExecuteAs(db, alfaStock, "UPDATE appointments SET notes = 'changed'"));
            // Nor give them leave; whoever plans enters and removes the leave of their own.
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE days_off SET tenant_id = 1 WHERE tenant_id = 2"));
            Assert.Equal(0, await ExecuteAs(db, alfaStock, "DELETE FROM days_off"));
            Assert.Equal(1, await ExecuteAs(db, alfaClerk, "DELETE FROM days_off"));
            // A merged client's code: everyone finds the client by it, only the Admin merges, and never into another company.
            Assert.Equal(1L, await As<long>(db, alfaStock, "SELECT count(*) FROM client_former_codes"));
            Assert.Equal(0L, await As<long>(db, stranger, "SELECT count(*) FROM client_former_codes"));
            Assert.Equal(0, await ExecuteAs(db, alfaClerk, "UPDATE client_former_codes SET code = 'changed'"));
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE client_former_codes SET tenant_id = 1, code = 'theirs' WHERE tenant_id = 2"));
            await AssertDeniedAs(db, alfaClerk, "INSERT INTO client_distinctions (tenant_id, first_client_id, second_client_id, marked_at) SELECT 1, 0, id, now() FROM clients");
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                "INSERT INTO client_distinctions (tenant_id, first_client_id, second_client_id, marked_at) SELECT 1, min(id), max(id), now() FROM clients"));
            // How long the company's work takes: everyone reads theirs, its Admin alone sets it.
            Assert.Equal(1L, await As<long>(db, alfaStock, "SELECT count(*) FROM installation_times"));
            Assert.Equal(0L, await As<long>(db, stranger, "SELECT count(*) FROM installation_times"));
            Assert.Equal(0, await ExecuteAs(db, alfaClerk, "UPDATE installation_times SET hours_per_day = 7"));
            Assert.Equal(1, await ExecuteAs(db, alfaAdmin, "UPDATE installation_times SET hours_per_day = 7"));
            // From when on something needs attention: the same.
            Assert.Equal(1L, await As<long>(db, alfaStock, "SELECT count(*) FROM attention_limits"));
            Assert.Equal(0L, await As<long>(db, stranger, "SELECT count(*) FROM attention_limits"));
            Assert.Equal(0, await ExecuteAs(db, alfaClerk, "UPDATE attention_limits SET idle_quote_days = 7"));
            Assert.Equal(1, await ExecuteAs(db, alfaAdmin, "UPDATE attention_limits SET idle_quote_days = 7"));
            // Which units go together: the same, and never with another company's.
            foreach (var table in new[] { "outdoor_unit_matrices", "matrix_indoor_units", "matrix_combinations" })
            {
                Assert.Equal(1L, await As<long>(db, alfaStock, $"SELECT count(*) FROM {table}"));
                Assert.Equal(0L, await As<long>(db, stranger, $"SELECT count(*) FROM {table}"));
                Assert.Equal(0, await ExecuteAs(db, alfaClerk, $"DELETE FROM {table}"));
            }
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(
                "UPDATE matrix_indoor_units SET product_id = (SELECT id FROM products WHERE tenant_id = 2) WHERE tenant_id = 1"));
            // Nor send an installer to work in another company's store.
            await db.Database.ExecuteSqlRawAsync("INSERT INTO installers (tenant_id, name, active, store_id) VALUES (1, 'Aldo', true, 2)");
            await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync("UPDATE installers SET store_id = 3 WHERE name = 'Aldo'"));
            // A history the API alone writes: not even the company's Admin may, through the Data API.
            var rewritten = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAs(db, alfaAdmin, "UPDATE product_prices SET price = 1"));
            Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, rewritten.SqlState);
            Assert.Equal(1, await db.Database.ExecuteSqlRawAsync("DELETE FROM products WHERE tenant_id = 2")); // takes its history with it
            Assert.Equal(1L, await Scalar<long>(db, "SELECT count(*) FROM product_prices"));
            Assert.Equal(1L, await Scalar<long>(db, "SELECT count(*) FROM matrix_combinations"));
            Assert.Equal(0, await ExecuteAs(db, alfaClerk, "DELETE FROM clients")); // master data: Admin only
            Assert.Equal(1, await ExecuteAs(db, alfaClerk, "UPDATE clients SET full_name = 'Alfa client (edited)'"));
            await AssertDeniedAs(db, alfaAdmin, "INSERT INTO vat_options (code, label, sort_order, active, blend_shape, machines_multiplier, installation_multiplier) VALUES ('X', 'X', 9, true, 'None', 1, 1)");
            Assert.Equal(0, await ExecuteAs(db, alfaAdmin, "UPDATE quote_status_events SET notes = 'rewritten'")); // history is append-only

            // F-Gas records: append-only too, corrected by a void of a record one can see.
            Assert.Equal(1L, await As<long>(db, alfaAdmin, "SELECT count(*) FROM f_gas_record_voids"));
            Assert.Equal(0L, await As<long>(db, alfaClerk, "SELECT count(*) FROM f_gas_record_voids")); // store 2's
            foreach (var sql in new[] { "UPDATE f_gas_records SET kilograms_of_gas = 9", "DELETE FROM f_gas_records", "DELETE FROM f_gas_record_voids" })
            {
                Assert.Equal(0, await ExecuteAs(db, alfaAdmin, sql));
            }
            const string voidAll = "INSERT INTO f_gas_record_voids (tenant_id, f_gas_record_id, reason, voided_at) SELECT tenant_id, id, 'Twice', now() FROM f_gas_records";
            await AssertDeniedAs(db, alfaStock, voidAll);
            Assert.Equal(1, await ExecuteAs(db, alfaClerk, voidAll));

            // The tenant's Admin manages its own members; anonymous callers get nothing at all.
            Assert.Equal(4L, await As<long>(db, alfaAdmin, "SELECT count(*) FROM tenant_memberships"));
            Assert.Equal(4L, await As<long>(db, alfaAdmin, "SELECT count(*) FROM users"));
            Assert.Equal(0L, await As<long>(db, null, "SELECT (SELECT count(*) FROM clients) + (SELECT count(*) FROM tenants) + (SELECT count(*) FROM users)"));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    /// <summary>
    /// The audit log through the Data API: a company's Admin reads its own entries and no one
    /// else's; nobody else reads any; and no one — not even that Admin — adds, edits or deletes one.
    /// </summary>
    [Fact]
    public async Task Row_level_security_lets_only_the_companys_admin_read_its_audit_log()
    {
        if (Server is null) return;

        var alfaAdmin = Guid.NewGuid();
        var alfaClerk = Guid.NewGuid();
        var betaAdmin = Guid.NewGuid();

        await using var db = Open($"hvac_erp_rls_{Guid.NewGuid():N}", FixedTenantContext.System);
        try
        {
            await CreateDatabaseWithSupabaseStandInsAsync(db);
            await db.Database.MigrateAsync();

            await db.Database.ExecuteSqlRawAsync($"""
                INSERT INTO tenants (id, name, is_active, created_at) VALUES (2, 'Beta', true, now());
                INSERT INTO users (id, email, display_name, created_at, is_active) VALUES
                    ('{alfaAdmin}', 'a@x', 'a', now(), true), ('{alfaClerk}', 'c@x', 'c', now(), true), ('{betaAdmin}', 'b@x', 'b', now(), true);
                INSERT INTO tenant_memberships (tenant_id, user_id, role, all_stores, created_at) VALUES
                    (1, '{alfaAdmin}', 'Admin', true, now()), (1, '{alfaClerk}', 'Sales', true, now()), (2, '{betaAdmin}', 'Admin', true, now());
                INSERT INTO audit_entries (tenant_id, at, user_name, entity, entity_key, action, changes) VALUES
                    (1, now(), 'a@x', 'Product', '1', 'Updated', jsonb_build_object()), (2, now(), 'b@x', 'Product', '1', 'Updated', jsonb_build_object());
                """);

            Assert.Equal(1L, await As<long>(db, alfaAdmin, "SELECT count(*) FROM audit_entries WHERE tenant_id = 1"));
            Assert.Equal(1L, await As<long>(db, alfaAdmin, "SELECT count(*) FROM audit_entries"));
            Assert.Equal(2L, await As<long>(db, betaAdmin, "SELECT max(tenant_id)::bigint FROM audit_entries"));
            Assert.Equal(0L, await As<long>(db, alfaClerk, "SELECT count(*) FROM audit_entries")); // Sales: no
            Assert.Equal(0L, await As<long>(db, null, "SELECT count(*) FROM audit_entries"));      // anonymous: no

            // Append-only for the API alone: no grant to write, whatever the role.
            foreach (var sql in new[]
            {
                "INSERT INTO audit_entries (tenant_id, at, entity, entity_key, action, changes) VALUES (1, now(), 'Product', '9', 'Created', '{}')",
                "UPDATE audit_entries SET user_name = 'someone else'",
                "DELETE FROM audit_entries",
            })
            {
                var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAs(db, alfaAdmin, sql));
                Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
            }
            Assert.Equal(2L, await Scalar<long>(db, "SELECT count(*) FROM audit_entries"));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    /// <summary>The <c>auth.uid()</c> function, roles and grants a Supabase project provides out of the box.</summary>
    private static async Task CreateDatabaseWithSupabaseStandInsAsync(AppDbContext db)
    {
        var builder = new NpgsqlConnectionStringBuilder(db.Database.GetConnectionString());
        var database = builder.Database!;
        builder.Database = "postgres";
        await using (var admin = new NpgsqlConnection(builder.ConnectionString))
        {
            await admin.OpenAsync();
            await using var command = admin.CreateCommand();
            command.CommandText = """
                DO $do$ BEGIN
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'authenticated') THEN CREATE ROLE authenticated NOLOGIN; END IF;
                    IF NOT EXISTS (SELECT 1 FROM pg_roles WHERE rolname = 'anon') THEN CREATE ROLE anon NOLOGIN; END IF;
                END $do$;
                """;
            await command.ExecuteNonQueryAsync();

            // CREATE DATABASE cannot share a batch with anything else.
            command.CommandText = $"CREATE DATABASE \"{database}\"";
            await command.ExecuteNonQueryAsync();
        }

        await db.Database.ExecuteSqlRawAsync("""
            CREATE SCHEMA auth;
            CREATE FUNCTION auth.uid() RETURNS uuid LANGUAGE sql STABLE
                AS $fn$ SELECT nullif(current_setting('request.jwt.claim.sub', true), '')::uuid $fn$;
            GRANT USAGE ON SCHEMA auth TO authenticated, anon;
            GRANT USAGE ON SCHEMA public TO authenticated, anon;
            ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT ALL ON TABLES TO authenticated, anon;
            ALTER DEFAULT PRIVILEGES IN SCHEMA public GRANT ALL ON SEQUENCES TO authenticated, anon;
            """);
    }

    private static async Task<T> Scalar<T>(AppDbContext db, string sql) =>
        (T)(await RunAsync(db, null, false, sql, c => c.ExecuteScalarAsync()))!;

    /// <summary>A query as the Data API would run it for <paramref name="user"/> (null: anonymous).</summary>
    private static async Task<T> As<T>(AppDbContext db, Guid? user, string sql) =>
        (T)(await RunAsync(db, user, true, sql, c => c.ExecuteScalarAsync()))!;

    private static async Task<int> ExecuteAs(AppDbContext db, Guid? user, string sql) =>
        (int)(await RunAsync(db, user, true, sql, async c => await c.ExecuteNonQueryAsync()))!;

    private static async Task AssertDeniedAs(AppDbContext db, Guid user, string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteAs(db, user, sql));
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        Assert.Contains("row-level security", error.MessageText);
    }

    private static async Task AssertRejected(AppDbContext db, string sqlState, string constraintOrColumn, string sql)
    {
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlRawAsync(sql));
        Assert.Equal(sqlState, error.SqlState);
        Assert.Contains(constraintOrColumn, error.ConstraintName ?? error.ColumnName ?? error.MessageText);
    }

    private static async Task<object?> RunAsync(
        AppDbContext db, Guid? user, bool asDataApi, string sql, Func<DbCommand, Task<object?>> run)
    {
        var connection = db.Database.GetDbConnection();
        if (connection.State != ConnectionState.Open)
        {
            await connection.OpenAsync();
        }

        await using var transaction = await connection.BeginTransactionAsync();
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        if (asDataApi)
        {
            command.CommandText = user is null
                ? "SET LOCAL ROLE anon"
                : $"SET LOCAL ROLE authenticated; SELECT set_config('request.jwt.claim.sub', '{user}', true)";
            await command.ExecuteNonQueryAsync();
        }

        command.CommandText = sql;
        try
        {
            var result = await run(command);
            await transaction.CommitAsync();
            return result;
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }
}
