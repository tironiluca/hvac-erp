using System.Text.Json;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Pricing;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>New revision, new version and duplicate: the numbering, what the copy carries and what stays behind.</summary>
public class QuoteCopyTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly QuoteService _sut;
    private readonly Client _client;
    private readonly Client _other;
    private readonly Product _external;
    private readonly Product _internal;
    private readonly ServiceItem _labour;
    private readonly ExtraType _crane;
    private readonly IncentiveScheme _discount;

    public QuoteCopyTests()
    {
        TestDb.SeedVatOptions(_db);
        TestDb.SeedBaseInstallationItems(_db);
        var list = TestDb.AddPriceList(_db);
        _external = TestDb.AddProduct(_db, list, 1000m);
        _internal = TestDb.AddProduct(_db, list, 300m);
        _discount = TestDb.SeedIncentiveSchemes(_db)[IncentiveSchemeDefaults.InvoiceDiscount50];
        _client = TestDb.AddClient(_db);
        _other = TestDb.AddClient(_db, "CP0002", "Another client");
        _labour = _db.ServiceItems.Add(new ServiceItem { Code = "LABOUR", Name = "Labour", Price = 40m }).Entity;
        _crane = _db.ExtraTypes.Add(new ExtraType { Code = "CRANE", Label = "Crane", DefaultPrice = 90m, QuantityBased = true }).Entity;
        foreach (var code in new[] { QuoteDepartmentCodes.Store, QuoteDepartmentCodes.Field }.Where(c => _db.QuoteDepartments.Find(c) is null))
        {
            _db.QuoteDepartments.Add(new QuoteDepartment { Code = code, Label = code });
        }
        _db.SaveChanges();

        _sut = new QuoteService(_db, new QuoteNumberingService(_db), new QuotePricingService(_db), new FakeCurrentUser("sales@example.com"));
    }

    private Task<QuoteDetailDto> CreateSourceAsync() => _sut.CreateAsync(new UpsertQuoteRequest(
        ClientId: _client.Id,
        OperatorId: null,
        ParentQuoteId: null,
        Department: QuoteDepartmentCodes.Field,
        Predisposed: true,
        Vat: VatCodes.Standard22,
        ManualDiscount: -50m,
        InstallationAddress: "Via Roma 1",
        InstallationCity: "Bergamo",
        InstallationPositionNotes: "Behind the garage",
        Products: [new QuoteProductInput(_external.Id, ProductRole.ExternalUnit, 1), new QuoteProductInput(_internal.Id, ProductRole.InternalUnit, 2)],
        DuctedUnits: [],
        ServiceItems: [new QuoteServiceItemInput(_labour.Id, 3m)],
        Extras: [new QuoteExtraInput(_crane.Id, 2m)],
        FloorPlanSketch: JsonDocument.Parse("""{"version":1,"width":10,"height":10,"strokes":[{"color":"#000000","width":2,"opacity":1,"points":[[1,1],[5,5]]}]}""").RootElement,
        Incentives: [new QuoteIncentiveInput(_discount.Id)]));

    private static (int, int, int) Numbering(QuoteDetailDto quote) => (quote.Number, quote.Version, quote.Revision);

    private static object Content(QuoteDetailDto q) => new
    {
        q.Department, q.Predisposed, q.Vat, q.ManualDiscount,
        Products = string.Join(",", q.Products.Select(p => $"{p.Role}:{p.ProductId}x{p.Quantity}").Order()),
        Services = string.Join(",", q.ServiceItems.Select(s => $"{s.ServiceItemId}x{s.Quantity:0.##}")),
        Extras = string.Join(",", q.Extras.Select(e => $"{e.ExtraTypeId}x{e.Quantity:0.##}")),
        Incentives = string.Join(",", q.Incentives.Select(i => i.Code)),
    };

    [Fact]
    public async Task A_revision_of_a_confirmed_quote_is_a_new_draft_with_the_same_content()
    {
        var source = await CreateSourceAsync();
        await _sut.ToggleIncentiveConfirmationAsync(source.Id, _discount.Id);
        await _sut.ConfirmAsync(source.Id);
        var stored = _db.Quotes.Single(q => q.Id == source.Id);
        stored.PdfPath = "quotes/1.pdf";
        stored.Attachments.Add(new QuoteAttachment { FileName = "roof.jpg", FilePath = "quotes/1/roof.jpg" });
        await _db.SaveChangesAsync();

        var revision = await _sut.CreateRevisionAsync(source.Id);

        Assert.Equal((1, 1, 1), Numbering(revision));
        Assert.Equal(source.Id, revision.ParentQuoteId);
        Assert.Equal(QuoteStatusCodes.Draft, revision.CurrentStatus);
        Assert.Equal(Content(source), Content(revision));
        Assert.Equal(source.FinalPrice, revision.FinalPrice);
        Assert.Equal(("Via Roma 1", "Bergamo", "Behind the garage"),
            (revision.InstallationAddress, revision.InstallationCity, revision.InstallationPositionNotes));
        Assert.NotNull(revision.FloorPlanSketch);
        // What happened to the original stays with it.
        Assert.False(revision.Incentives.Single().Confirmed);
        Assert.False(revision.HasPdf);
        Assert.Empty(revision.StatusEvents);
        Assert.Empty(revision.Attachments);
        var original = await _sut.GetByIdAsync(source.Id);
        Assert.Equal((QuoteStatusCodes.Confirmed, true, true, 1),
            (original.CurrentStatus, original.Incentives.Single().Confirmed, original.HasPdf, original.Attachments.Count));
        Assert.Equal(2, original.Products.Count);
    }

    [Fact]
    public async Task A_copy_is_priced_from_todays_catalogue_and_leaves_the_original_price()
    {
        var source = await CreateSourceAsync();
        _external.Price += 200m;
        _external.PricePrepared = _external.Price;
        _labour.Price = 45m;
        await _db.SaveChangesAsync();

        var revision = await _sut.CreateRevisionAsync(source.Id);

        Assert.True(revision.FinalPrice > source.FinalPrice);
        Assert.Equal(45m, revision.ServiceItems.Single().UnitPrice);
        Assert.Equal(source.FinalPrice, (await _sut.GetByIdAsync(source.Id)).FinalPrice);
    }

    [Fact]
    public async Task Versions_and_revisions_count_on_within_their_number_whatever_the_units()
    {
        var first = await CreateSourceAsync();

        var secondVersion = await _sut.CreateVersionAsync(first.Id);
        var revisionOfFirst = await _sut.CreateRevisionAsync(first.Id);
        var revisionOfRevision = await _sut.CreateRevisionAsync(revisionOfFirst.Id);
        var thirdVersion = await _sut.CreateVersionAsync(revisionOfFirst.Id);
        var revisionOfSecond = await _sut.CreateRevisionAsync(secondVersion.Id);

        Assert.Equal((1, 2, 0), Numbering(secondVersion));
        Assert.Equal((1, 1, 1), Numbering(revisionOfFirst));
        Assert.Equal((1, 1, 2), Numbering(revisionOfRevision));
        Assert.Equal((1, 3, 0), Numbering(thirdVersion));
        Assert.Equal((1, 2, 1), Numbering(revisionOfSecond));
        Assert.All([secondVersion, revisionOfFirst, revisionOfRevision, thirdVersion, revisionOfSecond],
            q => Assert.Equal(first.Id, q.ParentQuoteId));
    }

    [Fact]
    public async Task A_duplicate_has_its_own_number_and_no_parent()
    {
        var source = await CreateSourceAsync();

        var duplicate = await _sut.DuplicateAsync(source.Id, new DuplicateQuoteRequest());

        Assert.Equal((2, 1, 0), Numbering(duplicate));
        Assert.Null(duplicate.ParentQuoteId);
        Assert.Equal((_client.Id, "Via Roma 1"), (duplicate.ClientId, duplicate.InstallationAddress));
        Assert.Equal(Content(source), Content(duplicate));
    }

    [Fact]
    public async Task A_duplicate_for_another_client_leaves_the_installation_site_behind()
    {
        var source = await CreateSourceAsync();

        var duplicate = await _sut.DuplicateAsync(source.Id, new DuplicateQuoteRequest(_other.Id));

        Assert.Equal(_other.Id, duplicate.ClientId);
        Assert.Equal(Content(source), Content(duplicate));
        Assert.Null(duplicate.InstallationAddress);
        Assert.Null(duplicate.InstallationCity);
        Assert.Null(duplicate.InstallationPositionNotes);
        Assert.Null(duplicate.FloorPlanSketch);
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DuplicateAsync(source.Id, new DuplicateQuoteRequest(999)));
    }

    [Fact]
    public async Task A_copy_keeps_what_has_been_retired_since()
    {
        var source = await CreateSourceAsync();
        _labour.Active = false;
        _crane.Active = false;
        _discount.Active = false;
        _db.VatOptions.Single(v => v.Code == VatCodes.Standard22).Active = false;
        await _db.SaveChangesAsync();

        Assert.Equal(Content(source), Content(await _sut.CreateRevisionAsync(source.Id)));
        Assert.Equal(Content(source), Content(await _sut.DuplicateAsync(source.Id, new DuplicateQuoteRequest(_other.Id))));
    }

    [Fact]
    public async Task Editing_a_revision_keeps_its_place_in_the_series()
    {
        var source = await CreateSourceAsync();
        var revision = await _sut.CreateRevisionAsync(source.Id);

        var saved = await _sut.UpdateAsync(revision.Id, new UpsertQuoteRequest(
            _client.Id, null, ParentQuoteId: null, QuoteDepartmentCodes.Store, true, VatCodes.Exempt, 0m, null, null, null,
            [new QuoteProductInput(_external.Id, ProductRole.ExternalUnit, 1)], [], [], []));

        Assert.Equal((1, 1, 1), Numbering(saved));
        Assert.Equal(source.Id, saved.ParentQuoteId);
    }

    [Fact]
    public async Task The_series_lists_every_version_and_revision_of_the_number_in_order()
    {
        var first = await CreateSourceAsync();
        var secondVersion = await _sut.CreateVersionAsync(first.Id);
        var revision = await _sut.CreateRevisionAsync(first.Id);
        await _sut.DuplicateAsync(first.Id, new DuplicateQuoteRequest());

        var series = await _sut.GetSeriesAsync(secondVersion.Id);

        Assert.Equal([first.Id, revision.Id, secondVersion.Id], series.Select(q => q.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetSeriesAsync(999));
    }

    [Fact]
    public async Task The_first_quote_of_a_series_cannot_be_deleted_before_the_others()
    {
        var source = await CreateSourceAsync();
        var revision = await _sut.CreateRevisionAsync(source.Id);

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.DeleteAsync(source.Id));
        await _sut.DeleteAsync(revision.Id);
        await _sut.DeleteAsync(source.Id);

        Assert.Empty(_db.Quotes);
    }

    [Fact]
    public async Task A_missing_quote_cannot_be_copied()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.CreateRevisionAsync(42));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.CreateVersionAsync(42));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DuplicateAsync(42, new DuplicateQuoteRequest()));
    }
}
