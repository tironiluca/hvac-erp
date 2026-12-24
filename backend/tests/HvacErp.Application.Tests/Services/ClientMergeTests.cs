using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Seed;

namespace HvacErp.Application.Tests.Services;

/// <summary>
/// Clients entered twice: which pairs are proposed, and making one of two without losing anything of either. The merge
/// itself also runs, with <c>POSTGRES_TEST_CONNECTION</c>, where foreign keys and transactions are real.
/// </summary>
public class ClientMergeTests
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");
    private static readonly FakeCurrentUser Admin = new("admin@example.com", "00000000-0000-0000-0000-00000000000a", UserRole.Admin);

    private static ClientMergeService Service(AppDbContext db, FakeCurrentUser? user = null) =>
        new(db, new ClientService(db, user ?? Admin), user ?? Admin, TimeProvider.System);

    private static Client Client(string code, string? taxCode = null, string? phone = null, string? email = null, string? name = null) =>
        new() { Code = code, FullName = name ?? code, TaxCode = taxCode, Phone = phone, Email = email };

    private static async Task<List<string>> PairsAsync(AppDbContext db) =>
        [.. (await Service(db).ListDuplicatesAsync(new PageRequest())).Items.Select(p => $"{p.First.Code}={p.Second.Code} {string.Join(",", p.Same)}{(p.Strong ? "!" : "")}")];

    [Fact]
    public async Task Proposes_pairs_the_surest_first()
    {
        var db = TestDb.Create();
        db.Clients.AddRange(
            Client("A", phone: "333 1234567", email: "a@example.com"),
            Client("B", "IT01234567890", "+39 3331234567"),
            Client("C", "01234567890"),
            Client("D", phone: "3331234567", email: "A@example.com"),
            Client("E", phone: "02 999999"));
        await db.SaveChangesAsync();

        Assert.Equal(["B=C TaxCode!", "A=D Phone,Email", "A=B Phone", "B=D Phone"], await PairsAsync(db));
        var second = await Service(db).ListDuplicatesAsync(new PageRequest { Size = 1, Page = 2 });
        Assert.Equal((4, "A", "D"), (second.Total, second.Items.Single().First.Code, second.Items.Single().Second.Code));
    }

    [Fact]
    public async Task Leaves_out_different_tax_codes_what_an_office_shares_and_who_was_said_to_be_different()
    {
        var db = TestDb.Create();
        db.Clients.AddRange(
            Client("WIFE", "RSSMRA80A41F205X", "0341 555010"), Client("HUSBAND", "BNCLGU80A01F205X", "0341 555010"),
            Client("BROTHER", phone: "02 5550101"), Client("SISTER", phone: "02 5550101"));
        db.Clients.AddRange(Enumerable.Range(1, 6).Select(i => Client($"FLAT{i}", email: "office@example.com")));
        await db.SaveChangesAsync();
        Assert.Equal(["BROTHER=SISTER Phone"], await PairsAsync(db));

        var (brother, sister) = (await IdAsync(db, "BROTHER"), await IdAsync(db, "SISTER"));
        await Service(db).SetDistinctAsync(new(sister, brother, true));
        await Service(db).SetDistinctAsync(new(brother, sister, true)); // twice is once
        Assert.Empty(await PairsAsync(db));
        Assert.Equal("admin@example.com", (await db.ClientDistinctions.SingleAsync()).MarkedBy);
        // Nor when one of them is edited; a third with the number still hears of both.
        var form = new ClientService(db, Admin);
        Assert.Empty(await form.FindMatchesAsync(new(null, "025550101", null, null, brother)));
        Assert.Equal(2, (await form.FindMatchesAsync(new(null, "025550101", null, null))).Count);

        await Service(db).SetDistinctAsync(new(brother, sister, false));
        Assert.Equal(["BROTHER=SISTER Phone"], await PairsAsync(db));
    }

    [Fact]
    public async Task Many_with_one_tax_code_are_each_shown_with_the_first()
    {
        var db = TestDb.Create();
        db.Clients.AddRange(Enumerable.Range(1, 8).Select(i => Client($"C{i}", "01234567890")));
        await db.SaveChangesAsync();

        Assert.Equal(Enumerable.Range(2, 7).Select(i => $"C1=C{i} TaxCode!"), await PairsAsync(db));
    }

    private static Task<int> IdAsync(AppDbContext db, string code) => db.Clients.Where(c => c.Code == code).Select(c => c.Id).SingleAsync();

    /// <summary>KEEP and GONE, a friend GONE referred, a quote and a repair of each, in two stores.</summary>
    private static async Task SeedAsync(AppDbContext db)
    {
        db.Stores.Add(new Store { Id = 2, TenantId = Tenant.DefaultId, Name = "North" });
        if (!db.Database.IsRelational()) db.Stores.Add(new Store { Id = Store.DefaultId, TenantId = Tenant.DefaultId, Name = "Main" });
        var keep = new Client { Code = "KEEP", FullName = "Mario Rossi", City = "Lecco", Phone = "0341 555010" };
        var gone = new Client { Code = "GONE", FullName = "Rossi Mario", City = "Como", Email = "mario@example.com", TaxCode = "RSSMRA80A01F205X", ReferredByClient = keep };
        var friend = new Client { Code = "FRIEND", FullName = "Friend", ReferredByClient = gone };
        db.Clients.AddRange(keep, gone, friend);
        db.Quotes.AddRange(
            new Quote { Client = keep, Number = 1 }, new Quote { Client = gone, Number = 2 }, new Quote { Client = gone, Number = 2, StoreId = 2 },
            new Quote { Client = friend, Number = 3 });
        db.Repairs.AddRange(
            new Repair { Client = gone, Description = "Noise", Type = RepairType.Repair, StoreId = 2 }, new Repair { Client = friend, Description = "Leak", Type = RepairType.Repair });
        await db.SaveChangesAsync();
        db.ClientFormerCodes.Add(new ClientFormerCode { ClientId = gone.Id, Code = "OLDER", MergedAt = DateTime.UtcNow });
        db.ClientDistinctions.Add(new ClientDistinction { FirstClientId = Math.Min(gone.Id, friend.Id), SecondClientId = Math.Max(gone.Id, friend.Id) });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
    }

    private static readonly ITenantContext BothStores = FixedTenantContext.For(Tenant.DefaultId, [Store.DefaultId, 2], Store.DefaultId);

    private static async Task<MergeClientsRequest> RequestAsync(AppDbContext db, string remove = "GONE", string keep = "KEEP", params ClientField[] take)
    {
        var preview = await Service(db).PreviewAsync(await IdAsync(db, keep), await IdAsync(db, remove));
        return new(preview.Remove.Client.Id, preview.Keep.Client.RowVersion, preview.Remove.Client.RowVersion, take);
    }

    private static async Task CheckMergeAsync(AppDbContext db)
    {
        await SeedAsync(db);
        var (keep, gone) = (await IdAsync(db, "KEEP"), await IdAsync(db, "GONE"));

        var preview = await Service(db).PreviewAsync(keep, gone);
        Assert.Equal((1, 0, 1), (preview.Keep.Quotes, preview.Keep.Repairs, preview.Keep.Referred));
        Assert.Equal((2, 1, 1), (preview.Remove.Quotes, preview.Remove.Repairs, preview.Remove.Referred));
        Assert.Equal("Mario Rossi", preview.Remove.ReferredByName);
        Assert.Empty(preview.Obstacles);
        var version = (await db.Quotes.AsNoTracking().FirstAsync(q => q.ClientId == gone)).ConcurrencyToken;

        var merged = await Service(db).MergeAsync(keep, await RequestAsync(db, take: [ClientField.Email, ClientField.TaxCode, ClientField.ReferredBy]));

        // What was asked for came over, the rest stayed; nobody refers themselves.
        Assert.Equal(("KEEP", "Mario Rossi", "Lecco", "0341 555010", "mario@example.com", "RSSMRA80A01F205X", (int?)null),
            (merged.Code, merged.FullName, merged.City, merged.Phone, merged.Email, merged.TaxCode, merged.ReferredByClientId));
        db.ChangeTracker.Clear();
        Assert.Equal(["FRIEND", "KEEP"], await db.Clients.Select(c => c.Code).OrderBy(c => c).ToListAsync());
        Assert.Equal((3, 1), (await db.Quotes.CountAsync(q => q.ClientId == keep), await db.Repairs.CountAsync(r => r.ClientId == keep)));
        Assert.Equal(1, await db.Quotes.CountAsync(q => q.Client.Code == "FRIEND"));
        Assert.Equal(keep, (await db.Clients.SingleAsync(c => c.Code == "FRIEND")).ReferredByClientId);
        // Whoever has one of the quotes open is told, instead of sending it back to a client who is no more.
        Assert.False(await db.Quotes.AnyAsync(q => q.ConcurrencyToken == version));

        // Its codes lead to the one that stayed, and nobody else may take them.
        Assert.Equal(["GONE", "OLDER"], await db.ClientFormerCodes.Where(c => c.ClientId == keep).Select(c => c.Code).OrderBy(c => c).ToListAsync());
        var clients = new ClientService(db, Admin);
        Assert.Equal(["KEEP"], (await clients.ListAsync(new ClientListQuery { Search = "gone" })).Items.Select(c => c.Code));
        Assert.Equal(["KEEP"], (await new SearchService(db).SearchAsync("older", 5)).Clients.Items.Select(c => c.Code));
        var taken = await Assert.ThrowsAsync<ConflictException>(() => clients.CreateAsync(new("Gone", "Someone", null, null, null, null, null, null, null, null, null, null)));
        Assert.Contains("KEEP Mario Rossi", taken.Message);

        // The trail says what became of whom, beside everything the other one held.
        var entry = await db.AuditEntries.SingleAsync(e => e.Action == AuditActions.Merged);
        Assert.Equal((nameof(Client), keep.ToString(), "admin@example.com"), (entry.Entity, entry.EntityKey, entry.UserName));
        using var changes = JsonDocument.Parse(entry.Changes);
        Assert.Equal("GONE Rossi Mario", changes.RootElement.GetProperty("Client").GetProperty("old").GetString());
        Assert.Equal(2, changes.RootElement.GetProperty("Quotes").GetProperty("new").GetInt32());
        var deleted = await db.AuditEntries.SingleAsync(e => e.Action == AuditActions.Deleted);
        Assert.Contains("Rossi Mario", deleted.Changes);
        Assert.Contains("Como", deleted.Changes);
    }

    [Fact]
    public Task Makes_one_client_of_two() => CheckMergeAsync(TestDb.Create(BothStores, user: Admin));

    [Fact]
    public async Task Refuses_what_cannot_be_reconciled_and_says_so_beforehand()
    {
        var db = TestDb.Create(BothStores, user: Admin);
        await SeedAsync(db);
        var (keep, gone) = (await db.Clients.SingleAsync(c => c.Code == "KEEP"), await db.Clients.SingleAsync(c => c.Code == "GONE"));
        keep.TaxCode = "BNCLGU80A01F205X";
        var order = new ErpOrderExport { QuoteId = (await db.Quotes.FirstAsync(q => q.ClientId == gone.Id)).Id, Connector = "Mock", Status = ErpExportStatuses.Failed };
        db.ErpOrderExports.Add(order);
        await db.SaveChangesAsync();

        Assert.Equal([ClientMergeObstacle.DifferentTaxCodes, ClientMergeObstacle.OrderNotSent], (await Service(db).PreviewAsync(keep.Id, gone.Id)).Obstacles);
        // The order names GONE, so the other way round only the tax codes are in the way.
        Assert.Equal([ClientMergeObstacle.DifferentTaxCodes], (await Service(db).PreviewAsync(gone.Id, keep.Id)).Obstacles);
        // Picking one of the two tax codes settles nothing.
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(async () =>
            await Service(db).MergeAsync(keep.Id, await RequestAsync(db, take: ClientField.TaxCode)));
        Assert.Contains("different tax codes", refused.Message);
        Assert.Contains("'GONE' has not reached the ERP", refused.Message);
        Assert.Equal(3, await db.Clients.CountAsync());

        keep.TaxCode = "RSS MRA 80A01 F205X";
        order.Status = ErpExportStatuses.Sent;
        await db.SaveChangesAsync();
        await Service(db).MergeAsync(keep.Id, await RequestAsync(db));
        Assert.Equal(2, await db.Clients.CountAsync());
    }

    [Fact]
    public async Task Is_for_an_admin_of_every_store_who_saw_both_as_they_are()
    {
        var database = Guid.NewGuid().ToString();
        var db = TestDb.Create(BothStores, database, Admin);
        await SeedAsync(db);
        var (keep, gone) = (await IdAsync(db, "KEEP"), await IdAsync(db, "GONE"));
        var request = await RequestAsync(db);

        var sales = new FakeCurrentUser("sales@example.com", "00000000-0000-0000-0000-00000000000b", UserRole.Sales);
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(db, sales).MergeAsync(keep, request));
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(db, sales).PreviewAsync(keep, gone));
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(db, sales).ListDuplicatesAsync(new PageRequest()));
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(db, sales).SetDistinctAsync(new(keep, gone, true)));

        var oneStore = TestDb.Create(databaseName: database, user: Admin);
        Assert.Contains("1 of the company's 2 stores", (await Assert.ThrowsAsync<BusinessRuleException>(() => Service(oneStore).MergeAsync(keep, request))).Message);
        await Assert.ThrowsAsync<BusinessRuleException>(() => Service(oneStore).PreviewAsync(keep, gone));

        var elsewhere = TestDb.Create(FixedTenantContext.For(7, 70), database, Admin);
        await Assert.ThrowsAsync<NotFoundException>(() => Service(elsewhere).MergeAsync(keep, request));
        await Assert.ThrowsAsync<NotFoundException>(() => Service(elsewhere).PreviewAsync(keep, gone));
        await Assert.ThrowsAsync<NotFoundException>(() => Service(elsewhere).SetDistinctAsync(new(keep, gone, true)));

        await Assert.ThrowsAsync<BusinessRuleException>(() => Service(db).MergeAsync(keep, request with { RemoveId = keep }));
        foreach (var seen in new[] { keep, gone })
        {
            var stale = Guid.NewGuid().ToString();
            await Assert.ThrowsAsync<StaleRecordException>(() => Service(db).MergeAsync(keep, seen == keep ? request with { KeepVersion = stale } : request with { RemoveVersion = stale }));
        }
        Assert.Equal(3, await db.Clients.CountAsync());
    }

    [Fact]
    public async Task Merges_in_postgres_all_or_nothing()
    {
        if (Server is null) return;

        var database = $"hvac_erp_merges_{Guid.NewGuid():N}";
        AppDbContext Open() => new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database={database}").UseSnakeCaseNamingConvention().Options, BothStores, Admin);

        await using var db = Open();
        try
        {
            await db.Database.MigrateAsync();
            await using (var seeding = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql($"{Server};Database={database}").UseSnakeCaseNamingConvention().Options, TestDb.DefaultTenant))
            {
                await DevDataSeeder.SeedAsync(seeding);
            }
            await CheckMergeAsync(db);

            // A quote entered for the one that goes while the merge runs: the merge gives way, and nothing of it stays.
            var late = new Client { Code = "LATE", FullName = "Late", Repairs = { new Repair { Description = "Drip", Type = RepairType.Repair } } };
            db.Clients.Add(late);
            await db.SaveChangesAsync();
            db.ChangeTracker.Clear();
            var request = await RequestAsync(db, "LATE");
            await using var merging = Open();
            merging.SavingChanges += (_, _) =>
            {
                using var other = Open();
                other.Quotes.Add(new Quote { ClientId = late.Id, Number = 99 });
                other.SaveChanges();
            };
            var keep = await IdAsync(db, "KEEP");
            var refused = await Assert.ThrowsAsync<ConflictException>(() => Service(merging).MergeAsync(keep, request));
            Assert.Contains("nothing was merged", refused.Message);
            Assert.Equal((1, 1), (await db.Quotes.CountAsync(q => q.ClientId == late.Id), await db.Repairs.CountAsync(r => r.ClientId == late.Id)));
            Assert.False(await db.ClientFormerCodes.AnyAsync(c => c.Code == "LATE"));

            await Service(db).MergeAsync(keep, await RequestAsync(db, "LATE"));
            db.ChangeTracker.Clear();
            Assert.Equal((4, 2), (await db.Quotes.CountAsync(q => q.ClientId == keep), await db.Repairs.CountAsync(r => r.ClientId == keep)));
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }
}
