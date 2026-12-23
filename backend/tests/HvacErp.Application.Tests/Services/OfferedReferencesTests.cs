using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>
/// The server side of the pickers' rule: a retired installer, operator, client source, product, service item,
/// extra type, VAT option, quote department, repair status or day slot stays on the records that already name it, but a record cannot be newly given one —
/// whoever calls the API. An installer who works for one store is likewise offered only there.
/// </summary>
public class OfferedReferencesTests
{
    private readonly AppDbContext _db;
    private readonly FakeCurrentUser _admin = new("admin@example.com", "00000000-0000-0000-0000-00000000000a", UserRole.Admin);

    public OfferedReferencesTests()
    {
        _db = TestDb.Create(databaseName: $"offered-{Guid.NewGuid():N}", user: _admin);
    }

    private static UpsertClientRequest ClientRequest(string code, string name, int? sourceId) =>
        new(code, name, null, null, null, null, null, null, null, null, sourceId, null);

    [Fact]
    public async Task A_client_keeps_a_retired_source_but_cannot_be_given_one()
    {
        var web = new ClientSource { Description = "Website", Active = false };
        var fair = new ClientSource { Description = "Trade fair", Active = false };
        _db.ClientSources.AddRange(web, fair);
        await _db.SaveChangesAsync();
        var clients = new ClientService(_db, new FakeCurrentUser());

        await Assert.ThrowsAsync<BusinessRuleException>(() => clients.CreateAsync(ClientRequest("C1", "Mario Rossi", web.Id)));
        await Assert.ThrowsAsync<NotFoundException>(() => clients.CreateAsync(ClientRequest("C1", "Mario Rossi", 404)));

        var client = TestDb.AddClient(_db);
        client.SourceId = web.Id;
        await _db.SaveChangesAsync();

        var kept = await clients.UpdateAsync(client.Id, ClientRequest(client.Code, "Mario Rossi Jr", web.Id));
        Assert.Equal(("Mario Rossi Jr", web.Id), (kept.FullName, kept.SourceId));
        await Assert.ThrowsAsync<BusinessRuleException>(() => clients.UpdateAsync(client.Id, ClientRequest(client.Code, "Mario Rossi", fair.Id)));
    }

    [Fact]
    public async Task A_quote_and_its_copies_keep_a_retired_product_but_cannot_be_given_one()
    {
        TestDb.SeedVatOptions(_db);
        TestDb.SeedBaseInstallationItems(_db);
        var priceList = TestDb.AddPriceList(_db);
        var sold = TestDb.AddProduct(_db, priceList, 1000m);
        var gone = TestDb.AddProduct(_db, priceList, 900m, brand: "Oldtimer");
        gone.Active = false;
        var client = TestDb.AddClient(_db);
        await _db.SaveChangesAsync();
        var quotes = new QuoteService(_db, new QuoteNumberingService(_db), new QuotePricingService(_db), _admin);

        UpsertQuoteRequest Request(params int[] productIds) => new(
            client.Id, null, null, QuoteDepartmentCodes.Store, true, VatCodes.Standard22, 0m, null, null, null,
            productIds.Select(id => new QuoteProductInput(id, ProductRole.ExternalUnit, 1)).ToList(), [], [], []);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.CreateAsync(Request(gone.Id)));
        Assert.Contains("Oldtimer", error.Message);
        await Assert.ThrowsAsync<NotFoundException>(() => quotes.CreateAsync(Request(404)));

        var quote = await quotes.CreateAsync(Request(sold.Id));
        sold.Active = false;
        await _db.SaveChangesAsync();

        Assert.Equal(sold.Id, Assert.Single((await quotes.UpdateAsync(quote.Id, Request(sold.Id))).Products).ProductId);
        await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.UpdateAsync(quote.Id, Request(sold.Id, gone.Id)));
        _db.ChangeTracker.Clear(); // the refused edit is still pending here; a request has its own context
        var copy = await quotes.DuplicateAsync(quote.Id, new DuplicateQuoteRequest(client.Id));
        Assert.Equal(sold.Id, Assert.Single(copy.Products).ProductId);
    }

    [Fact]
    public async Task A_quote_keeps_a_retired_operator_but_cannot_be_given_one()
    {
        TestDb.SeedVatOptions(_db);
        TestDb.SeedBaseInstallationItems(_db);
        var product = TestDb.AddProduct(_db, TestDb.AddPriceList(_db), 1000m);
        var client = TestDb.AddClient(_db);
        var seller = new Operator { Code = "S1", Name = "Seller" };
        var gone = new Operator { Code = "S2", Name = "Gone", Active = false };
        _db.Operators.AddRange(seller, gone);
        await _db.SaveChangesAsync();
        var quotes = new QuoteService(_db, new QuoteNumberingService(_db), new QuotePricingService(_db), _admin);

        UpsertQuoteRequest Request(int? operatorId) => new(
            client.Id, operatorId, null, QuoteDepartmentCodes.Store, true, VatCodes.Standard22, 0m, null, null, null,
            [new QuoteProductInput(product.Id, ProductRole.ExternalUnit, 1)], [], [], []);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.CreateAsync(Request(gone.Id)));
        Assert.Contains("Gone", error.Message);

        var quote = await quotes.CreateAsync(Request(seller.Id));
        _db.Operators.Single(o => o.Id == seller.Id).Active = false;
        await _db.SaveChangesAsync();

        var kept = await quotes.UpdateAsync(quote.Id, Request(seller.Id));
        Assert.Equal(seller.Id, kept.OperatorId);
        await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.UpdateAsync(quote.Id, Request(gone.Id)));
    }

    [Fact]
    public async Task A_quote_keeps_a_retired_vat_option_or_department_but_cannot_be_given_one()
    {
        TestDb.SeedVatOptions(_db);
        TestDb.SeedBaseInstallationItems(_db);
        _db.QuoteDepartments.AddRange(
            new QuoteDepartment { Code = QuoteDepartmentCodes.Store, Label = "Store" },
            new QuoteDepartment { Code = QuoteDepartmentCodes.Field, Label = "Field", Active = false });
        var product = TestDb.AddProduct(_db, TestDb.AddPriceList(_db), 1000m);
        var client = TestDb.AddClient(_db);
        await _db.SaveChangesAsync();
        _db.VatOptions.Single(v => v.Code == VatCodes.Exempt).Active = false;
        await _db.SaveChangesAsync();
        var quotes = new QuoteService(_db, new QuoteNumberingService(_db), new QuotePricingService(_db), _admin);

        UpsertQuoteRequest Request(string department, string vat) => new(
            client.Id, null, null, department, true, vat, 0m, null, null, null,
            [new QuoteProductInput(product.Id, ProductRole.ExternalUnit, 1)], [], [], []);

        var vat = await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.CreateAsync(Request(QuoteDepartmentCodes.Store, VatCodes.Exempt)));
        Assert.Contains("VAT option", vat.Message);
        await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.CreateAsync(Request(QuoteDepartmentCodes.Field, VatCodes.Standard22)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.CreateAsync(Request(QuoteDepartmentCodes.Store, "Nope")));

        var quote = await quotes.CreateAsync(Request(QuoteDepartmentCodes.Store, VatCodes.Reduced10));
        _db.VatOptions.Single(v => v.Code == VatCodes.Reduced10).Active = false;
        await _db.SaveChangesAsync();

        var kept = await quotes.UpdateAsync(quote.Id, Request(QuoteDepartmentCodes.Store, VatCodes.Reduced10));
        Assert.Equal(VatCodes.Reduced10, kept.Vat);
        await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.UpdateAsync(quote.Id, Request(QuoteDepartmentCodes.Store, VatCodes.Exempt)));
    }

    [Fact]
    public async Task An_installation_keeps_a_retired_slot_but_cannot_be_given_one()
    {
        TestDb.SeedDaySlots(_db);
        _db.DaySlots.Single(s => s.Code == DaySlotCodes.FullDay).Active = false;
        var quote = new Quote { Client = TestDb.AddClient(_db), Number = 1, CurrentStatus = QuoteStatusCodes.Confirmed };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();
        var installations = new InstallationService(_db, _admin, new RecordingCalendarNotifier());
        var date = DateTime.UtcNow.Date.AddDays(3);

        await Assert.ThrowsAsync<BusinessRuleException>(() => installations.CreateAsync(
            new UpsertScheduledInstallationRequest(quote.Id, date, DaySlotCodes.FullDay, null, [])));
        var created = await installations.CreateAsync(new UpsertScheduledInstallationRequest(quote.Id, date, DaySlotCodes.Afternoon, null, []));
        _db.DaySlots.Single(s => s.Code == DaySlotCodes.Afternoon).Active = false;
        await _db.SaveChangesAsync();

        var moved = await installations.UpdateAsync(created.Id,
            new UpsertScheduledInstallationRequest(quote.Id, date.AddDays(1), DaySlotCodes.Afternoon, null, []));
        Assert.Equal(DaySlotCodes.Afternoon, moved.Slot);
        await Assert.ThrowsAsync<BusinessRuleException>(() => installations.UpdateAsync(created.Id,
            new UpsertScheduledInstallationRequest(quote.Id, date, DaySlotCodes.FullDay, null, [])));
    }

    [Fact]
    public async Task An_installation_keeps_a_retired_installer_but_cannot_be_given_one()
    {
        TestDb.SeedDaySlots(_db);
        var aldo = new Installer { Name = "Aldo", Crew = 1 };
        var bruno = new Installer { Name = "Bruno", Crew = 1, Active = false };
        _db.Installers.AddRange(aldo, bruno);
        var quote = new Quote { Client = TestDb.AddClient(_db), Number = 1, CurrentStatus = QuoteStatusCodes.Confirmed };
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();
        var installations = new InstallationService(_db, _admin, new RecordingCalendarNotifier());
        var date = DateTime.UtcNow.Date.AddDays(3);

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => installations.CreateAsync(
            new UpsertScheduledInstallationRequest(quote.Id, date, DaySlotCodes.Morning, null, [aldo.Id, bruno.Id])));
        Assert.Contains("Bruno", refused.Message);
        await Assert.ThrowsAsync<NotFoundException>(() => installations.CreateAsync(
            new UpsertScheduledInstallationRequest(quote.Id, date, DaySlotCodes.Morning, null, [404])));

        var created = await installations.CreateAsync(new UpsertScheduledInstallationRequest(quote.Id, date, DaySlotCodes.Morning, null, [aldo.Id]));
        aldo.Active = false;
        await _db.SaveChangesAsync();

        // Moving the job keeps its crew, retired or not; adding a retired installer does not.
        var moved = await installations.UpdateAsync(created.Id,
            new UpsertScheduledInstallationRequest(quote.Id, date.AddDays(1), DaySlotCodes.Afternoon, null, [aldo.Id]));
        Assert.Equal([aldo.Id], moved.Installers.Select(i => i.Id));
        await Assert.ThrowsAsync<BusinessRuleException>(() => installations.UpdateAsync(created.Id,
            new UpsertScheduledInstallationRequest(quote.Id, date, DaySlotCodes.Morning, null, [aldo.Id, bruno.Id])));
    }

    [Fact]
    public async Task A_repair_visit_cannot_be_given_a_retired_installer()
    {
        var gone = new Installer { Name = "Gone", Active = false };
        var repair = new Repair { Client = TestDb.AddClient(_db), Description = "Noise", Type = RepairType.Repair };
        _db.AddRange(gone, repair);
        await _db.SaveChangesAsync();
        var repairs = new RepairService(_db, _admin);

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            repairs.AddScheduleEntryAsync(repair.Id, new SaveRepairScheduleEntryRequest(gone.Id, DateTime.UtcNow, null)));
        var visit = await repairs.AddScheduleEntryAsync(repair.Id, new SaveRepairScheduleEntryRequest(null, DateTime.UtcNow, "Anyone"));
        Assert.Null(visit.InstallerId);
    }

    [Fact]
    public async Task An_installer_of_another_store_cannot_be_newly_named_but_stays_where_they_are()
    {
        TestDb.SeedDaySlots(_db);
        TestDb.SeedFGasLookups(_db);
        TestDb.EnsureTenant(_db);
        _db.Stores.AddRange(new Store { Id = Store.DefaultId, Name = "Centre" }, new Store { Id = 2, Name = "Airport" });
        var here = new Installer { Name = "Aldo", Crew = 1, StoreId = Store.DefaultId };
        var anywhere = new Installer { Name = "Bruno", Crew = 1 };
        var elsewhere = new Installer { Name = "Carla", Crew = 1, StoreId = 2 };
        _db.Installers.AddRange(here, anywhere, elsewhere);
        var quote = new Quote { Client = TestDb.AddClient(_db), Number = 1, CurrentStatus = QuoteStatusCodes.Confirmed };
        var repair = new Repair { Client = quote.Client, Description = "Noise", Type = RepairType.Repair };
        _db.AddRange(quote, repair);
        await _db.SaveChangesAsync();
        var installations = new InstallationService(_db, _admin, new RecordingCalendarNotifier());
        var repairs = new RepairService(_db, _admin);
        var records = new FGasRecordService(_db, _admin, TimeProvider.System);
        var date = DateTime.UtcNow.Date.AddDays(3);
        UpsertScheduledInstallationRequest Job(params int[] crew) => new(quote.Id, date, DaySlotCodes.Morning, null, [.. crew]);
        UpsertFGasRecordRequest Check(int technician) =>
            new(null, repair.Id, "R32", FGasRecordTypeCodes.LeakCheck, 0m, false, technician, false);

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => installations.CreateAsync(Job(here.Id, elsewhere.Id)));
        Assert.Contains("'Carla' works for another store", refused.Message);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            repairs.AddScheduleEntryAsync(repair.Id, new SaveRepairScheduleEntryRequest(elsewhere.Id, date, null)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => records.CreateAsync(Check(elsewhere.Id)));

        var job = await installations.CreateAsync(Job(here.Id, anywhere.Id));
        await repairs.AddScheduleEntryAsync(repair.Id, new SaveRepairScheduleEntryRequest(anywhere.Id, date, null));
        await records.CreateAsync(Check(here.Id));

        // Moved to the other store: still on the job, also when it is moved to another day.
        here.StoreId = 2;
        await _db.SaveChangesAsync();
        var moved = await installations.RescheduleAsync(job.Id,
            new RescheduleInstallationRequest(date.AddDays(1), DaySlotCodes.Morning, [here.Id, anywhere.Id], job.RowVersion));
        Assert.Equal([here.Id, anywhere.Id], moved.Installers.Select(i => i.Id).Order());
        await Assert.ThrowsAsync<BusinessRuleException>(() => installations.UpdateAsync(job.Id, Job(here.Id, elsewhere.Id)));
    }

    [Fact]
    public async Task A_quote_keeps_a_retired_service_item_or_extra_but_cannot_be_given_one()
    {
        TestDb.SeedVatOptions(_db);
        TestDb.SeedBaseInstallationItems(_db);
        var product = TestDb.AddProduct(_db, TestDb.AddPriceList(_db), 1000m);
        var client = TestDb.AddClient(_db);
        var bracket = new ServiceItem { Name = "Wall bracket", Price = 40m };
        var oldHose = new ServiceItem { Name = "Old hose", Price = 10m, Active = false };
        var wiring = new ExtraType { Code = "WIRING", Label = "Wiring", DefaultPrice = 20m };
        var ladder = new ExtraType { Code = "LADDER", Label = "Ladder", DefaultPrice = 250m, Active = false };
        _db.ServiceItems.AddRange(bracket, oldHose);
        _db.ExtraTypes.AddRange(wiring, ladder);
        await _db.SaveChangesAsync();
        var quotes = new QuoteService(_db, new QuoteNumberingService(_db), new QuotePricingService(_db), _admin);

        UpsertQuoteRequest Request(int serviceItemId, int extraTypeId) => new(
            client.Id, null, null, QuoteDepartmentCodes.Store, true, VatCodes.Standard22, 0m, null, null, null,
            [new QuoteProductInput(product.Id, ProductRole.ExternalUnit, 1)], [],
            [new QuoteServiceItemInput(serviceItemId, 1)], [new QuoteExtraInput(extraTypeId, 1)]);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.CreateAsync(Request(oldHose.Id, wiring.Id)));
        Assert.Contains("Old hose", error.Message);
        error = await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.CreateAsync(Request(bracket.Id, ladder.Id)));
        Assert.Contains("Ladder", error.Message);
        await Assert.ThrowsAsync<NotFoundException>(() => quotes.CreateAsync(Request(404, wiring.Id)));

        var quote = await quotes.CreateAsync(Request(bracket.Id, wiring.Id));
        _db.ServiceItems.Single(s => s.Id == bracket.Id).Active = false;
        _db.ExtraTypes.Single(e => e.Id == wiring.Id).Active = false;
        await _db.SaveChangesAsync();

        var kept = await quotes.UpdateAsync(quote.Id, Request(bracket.Id, wiring.Id));
        Assert.Equal(bracket.Id, Assert.Single(kept.ServiceItems).ServiceItemId);
        Assert.Equal(wiring.Id, Assert.Single(kept.Extras).ExtraTypeId);
        await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.UpdateAsync(quote.Id, Request(oldHose.Id, wiring.Id)));
    }

    [Fact]
    public async Task A_repair_keeps_a_retired_service_item_but_cannot_be_given_one()
    {
        var client = TestDb.AddClient(_db);
        var bracket = new ServiceItem { Name = "Wall bracket", Price = 40m };
        var oldHose = new ServiceItem { Name = "Old hose", Price = 10m, Active = false };
        _db.ServiceItems.AddRange(bracket, oldHose);
        await _db.SaveChangesAsync();
        var repairs = new RepairService(_db, _admin);

        UpsertRepairRequest Request(params int[] serviceItemIds) => new(
            client.Id, null, RepairType.Repair, null, "Noise", false, false, false, 1, 1, 0m, null,
            [.. serviceItemIds.Select(id => new RepairServiceItemInput(id, 1))]);

        await Assert.ThrowsAsync<BusinessRuleException>(() => repairs.CreateAsync(Request(oldHose.Id)));

        var repair = await repairs.CreateAsync(Request(bracket.Id));
        _db.ServiceItems.Single(s => s.Id == bracket.Id).Active = false;
        await _db.SaveChangesAsync();

        var kept = await repairs.UpdateAsync(repair.Id, Request(bracket.Id));
        Assert.Equal(bracket.Id, Assert.Single(kept.ServiceItems).ServiceItemId);
        await Assert.ThrowsAsync<BusinessRuleException>(() => repairs.UpdateAsync(repair.Id, Request(bracket.Id, oldHose.Id)));
    }
}
