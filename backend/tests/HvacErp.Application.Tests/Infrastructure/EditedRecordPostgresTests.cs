using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Seed;

namespace HvacErp.Application.Tests.Infrastructure;

/// <summary>
/// Two saves of one record at the same moment, on a real Postgres: both read it before either wrote.
/// Runs only when <c>POSTGRES_TEST_CONNECTION</c> is set.
/// </summary>
public class EditedRecordPostgresTests : IAsyncLifetime
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");
    private readonly string _database = $"hvac_erp_edits_{Guid.NewGuid():N}";

    private AppDbContext Open(Func<Task>? beforeSaving = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database={_database};Pooling=false").UseSnakeCaseNamingConvention();
        if (beforeSaving is not null)
        {
            options.AddInterceptors(new BeforeSaving(beforeSaving));
        }
        return new AppDbContext(options.Options, TestDb.DefaultTenant);
    }

    public async Task InitializeAsync()
    {
        if (Server is null) return;
        await using var db = Open();
        await db.Database.MigrateAsync();
        await DevDataSeeder.SeedAsync(db);
    }

    public async Task DisposeAsync()
    {
        if (Server is null) return;
        await using var db = Open();
        await db.Database.EnsureDeletedAsync();
    }

    private static RepairService Repairs(AppDbContext db, string who) => new(db, new FakeCurrentUser(who));

    private static QuoteService Quotes(AppDbContext db, string who) =>
        new(db, new QuoteNumberingService(db), new QuotePricingService(db), new FakeCurrentUser(who));

    [Fact]
    public async Task Of_two_saves_at_the_same_moment_one_is_refused()
    {
        if (Server is null) return;

        int client, labour, unit;
        RepairDetailDto repair;
        QuoteDetailDto quote;
        await using (var db = Open())
        {
            var (person, item) = (new Client { Code = "E1", FullName = "Client" }, new ServiceItem { Name = "Edited labour", Price = 50m });
            var outdoor = new Product { Brand = "Acme", Model = "E1", PriceListId = await db.ProductPriceLists.Select(p => p.Id).FirstAsync() };
            db.AddRange(person, item, outdoor);
            await db.SaveChangesAsync();
            (client, labour, unit) = (person.Id, item.Id, outdoor.Id);
            repair = await Repairs(db, "anna").CreateAsync(RepairOf("Leak", 1));
            quote = await Quotes(db, "anna").CreateAsync(QuoteOf("Ground floor", 1));
        }

        UpsertRepairRequest RepairOf(string description, decimal hours) => new(
            client, null, RepairType.Repair, null, description, false, false, false, 1, 1, 0m, null, [new RepairServiceItemInput(labour, hours)]);
        UpsertQuoteRequest QuoteOf(string notes, decimal hours) => new(
            client, null, null, QuoteDepartmentCodes.Store, true, VatCodes.Exempt, 0m, null, null, notes,
            [new QuoteProductInput(unit, ProductRole.ExternalUnit, 1)], [], [new QuoteServiceItemInput(labour, hours)], []);

        // Bruno has read and checked both when Anna's saves get in first.
        await using (var late = Open(async () =>
        {
            await using var first = Open();
            await Repairs(first, "anna").UpdateAsync(repair.Id, RepairOf("Leak", 2) with { RowVersion = repair.RowVersion });
        }))
        {
            var stale = await Assert.ThrowsAsync<StaleRecordException>(
                () => Repairs(late, "bruno").UpdateAsync(repair.Id, RepairOf("Leak, urgent", 5) with { RowVersion = repair.RowVersion }));
            Assert.Equal("anna", stale.Changed.By);
        }

        // Also a page of the previous release, which sends no version.
        await using (var late = Open(async () =>
        {
            await using var first = Open();
            await Quotes(first, "anna").UpdateAsync(quote.Id, QuoteOf("Ground floor", 2) with { RowVersion = quote.RowVersion });
        }))
        {
            await Assert.ThrowsAsync<StaleRecordException>(() => Quotes(late, "bruno").UpdateAsync(quote.Id, QuoteOf("First floor", 5)));
        }

        // Nor is what was not seen confirmed.
        await using (var late = Open(async () =>
        {
            await using var first = Open();
            await Quotes(first, "anna").UpdateAsync(quote.Id, QuoteOf("Ground floor", 3));
        }))
        {
            await Assert.ThrowsAsync<StaleRecordException>(() => Quotes(late, "bruno").ConfirmAsync(quote.Id));
        }

        await using var check = Open();
        var (repaired, quoted) = (await Repairs(check, "x").GetByIdAsync(repair.Id), await Quotes(check, "x").GetByIdAsync(quote.Id));
        Assert.Equal(("Leak", 2m), (repaired.Description, Assert.Single(repaired.ServiceItems).Quantity));
        Assert.Equal(("Ground floor", 3m, false), (quoted.InstallationPositionNotes, Assert.Single(quoted.ServiceItems).Quantity, quoted.Confirmed));
    }

    [Fact]
    public async Task A_record_the_previous_release_added_is_edited_like_any_other()
    {
        if (Server is null) return;

        await using var db = Open();
        await db.Database.ExecuteSqlRawAsync("INSERT INTO clients (tenant_id, code, full_name) VALUES (1, 'OLD', 'Old Client')");
        var sut = new ClientService(db, new FakeCurrentUser("anna"));
        var opened = Assert.Single((await sut.ListAsync(new ClientListQuery { Search = "OLD" })).Items);

        var request = new UpsertClientRequest("OLD", "Old Client", null, "Como", null, null, null, null, null, null, null, null, opened.RowVersion);
        await sut.UpdateAsync(opened.Id, request);
        db.ChangeTracker.Clear();
        await Assert.ThrowsAsync<StaleRecordException>(() => sut.UpdateAsync(opened.Id, request));
    }

    /// <summary>Lets something else happen once, between what a service read and what it writes.</summary>
    private sealed class BeforeSaving(Func<Task> meanwhile) : SaveChangesInterceptor
    {
        private Func<Task>? _meanwhile = meanwhile;

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Exchange(ref _meanwhile, null) is { } act)
            {
                await act();
            }
            return result;
        }
    }
}
