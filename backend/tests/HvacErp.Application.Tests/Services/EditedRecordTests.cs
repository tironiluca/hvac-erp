using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>Two people with the same record open: the second save does not undo the first unseen.</summary>
public class EditedRecordTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly Client _client;
    private readonly Product _outdoor;
    private readonly ServiceItem _labour = new() { Name = "Labour", Price = 50m };

    public EditedRecordTests()
    {
        TestDb.SeedVatOptions(_db);
        TestDb.SeedBaseInstallationItems(_db);
        _outdoor = TestDb.AddProduct(_db, TestDb.AddPriceList(_db), 1000m);
        _client = TestDb.AddClient(_db);
        _db.Add(_labour);
        _db.SaveChanges();
    }

    private QuoteService Quotes(string who) =>
        new(_db, new QuoteNumberingService(_db), new QuotePricingService(_db), new FakeCurrentUser(who));

    private RepairService Repairs(string who) => new(_db, new FakeCurrentUser(who));

    private UpsertQuoteRequest QuoteOf(string? notes, params QuoteServiceItemInput[] items) => new(
        _client.Id, null, null, QuoteDepartmentCodes.Store, true, VatCodes.Exempt, 0m, null, null, notes,
        [new QuoteProductInput(_outdoor.Id, ProductRole.ExternalUnit, 1)], [], [.. items], []);

    private UpsertRepairRequest RepairOf(string description, params RepairServiceItemInput[] items) => new(
        _client.Id, null, RepairType.Repair, null, description, false, false, false, 1, 1, 0m, null, [.. items]);

    private UpsertClientRequest ClientOf(string? city) => new(
        _client.Code, _client.FullName, null, city, null, null, null, null, null, null, null, null);

    [Fact]
    public async Task A_stale_save_of_a_client_is_refused_and_says_whose_edit_it_would_undo()
    {
        var (anna, bruno) = (new ClientService(_db, new FakeCurrentUser("anna")), new ClientService(_db, new FakeCurrentUser("bruno")));
        var opened = await anna.GetByIdAsync(_client.Id);
        var saved = await anna.UpdateAsync(_client.Id, ClientOf("Como") with { RowVersion = opened.RowVersion });
        Assert.NotEqual(opened.RowVersion, saved.RowVersion);

        var stale = await Assert.ThrowsAsync<StaleRecordException>(
            () => bruno.UpdateAsync(_client.Id, ClientOf("Lecco") with { RowVersion = opened.RowVersion }));

        Assert.Equal(("anna", saved.RowVersion), (stale.Changed.By, stale.Changed.RowVersion));
        Assert.NotNull(stale.Changed.At);
        Assert.Equal("Como", (await bruno.GetByIdAsync(_client.Id)).City);

        // Told of it, he may replace it. A page of the previous release sends no version, and saves as it did.
        Assert.Equal("Lecco", (await bruno.UpdateAsync(_client.Id, ClientOf("Lecco") with { RowVersion = stale.Changed.RowVersion })).City);
        Assert.Equal("Monza", (await bruno.UpdateAsync(_client.Id, ClientOf("Monza"))).City);
    }

    [Fact]
    public async Task An_edit_of_a_quotes_lines_alone_makes_what_others_have_open_stale()
    {
        var opened = await Quotes("anna").CreateAsync(QuoteOf("Third floor"));
        var saved = await Quotes("anna").UpdateAsync(opened.Id, QuoteOf("Third floor", new QuoteServiceItemInput(_labour.Id, 2)) with { RowVersion = opened.RowVersion });

        await Assert.ThrowsAsync<StaleRecordException>(
            () => Quotes("bruno").UpdateAsync(opened.Id, QuoteOf("Fourth floor") with { RowVersion = opened.RowVersion }));
        _db.ChangeTracker.Clear();

        var now = await Quotes("bruno").GetByIdAsync(opened.Id);
        Assert.Equal(("Third floor", 2m, saved.RowVersion), (now.InstallationPositionNotes, Assert.Single(now.ServiceItems).Quantity, now.RowVersion));
    }

    [Fact]
    public async Task A_quote_is_confirmed_as_it_was_seen()
    {
        var opened = await Quotes("anna").CreateAsync(QuoteOf(null));
        var saved = await Quotes("anna").UpdateAsync(opened.Id, QuoteOf("Cheaper") with { RowVersion = opened.RowVersion });

        await Assert.ThrowsAsync<StaleRecordException>(() => Quotes("bruno").ConfirmAsync(opened.Id, opened.RowVersion));
        _db.ChangeTracker.Clear();
        Assert.False((await Quotes("bruno").GetByIdAsync(opened.Id)).Confirmed);

        await Quotes("bruno").ConfirmAsync(opened.Id, saved.RowVersion);
        Assert.NotEqual(saved.RowVersion, (await Quotes("bruno").GetByIdAsync(opened.Id)).RowVersion);
    }

    [Fact]
    public async Task What_is_not_an_edit_leaves_a_quote_open_elsewhere_as_it_was()
    {
        var opened = await Quotes("anna").CreateAsync(QuoteOf(null));

        await Quotes("bruno").MarkSurveyDoneAsync(opened.Id);
        await Quotes("bruno").RecallAsync(opened.Id, new RecallQuoteRequest("Called"));
        (await _db.Quotes.FindAsync(opened.Id))!.PdfPath = "quotes/1/quote.pdf";
        await _db.SaveChangesAsync();

        Assert.Equal("Third floor", (await Quotes("anna").UpdateAsync(opened.Id, QuoteOf("Third floor") with { RowVersion = opened.RowVersion })).InstallationPositionNotes);
    }

    [Fact]
    public async Task An_edit_of_a_repairs_lines_alone_makes_what_others_have_open_stale()
    {
        var opened = await Repairs("anna").CreateAsync(RepairOf("Leak"));
        await Repairs("anna").UpdateAsync(opened.Id, RepairOf("Leak", new RepairServiceItemInput(_labour.Id, 3)) with { RowVersion = opened.RowVersion });

        var stale = await Assert.ThrowsAsync<StaleRecordException>(
            () => Repairs("bruno").UpdateAsync(opened.Id, RepairOf("Leak, urgent") with { RowVersion = opened.RowVersion }));
        _db.ChangeTracker.Clear();

        Assert.Equal("anna", stale.Changed.By);
        var now = await Repairs("bruno").GetByIdAsync(opened.Id);
        Assert.Equal(("Leak", 3m), (now.Description, Assert.Single(now.ServiceItems).Quantity));
    }
}
