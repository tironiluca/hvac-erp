using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Import;

namespace HvacErp.Application.Tests.Import;

/// <summary>
/// The legacy importer on open quotes and repairs: numbers with versions and revisions, the old
/// system's statuses mapped, lines at the imported price, and reruns that never undo work done here.
/// </summary>
public class LegacyOpenWorkImportTests
{
    private readonly string _database = $"import-open-{Guid.NewGuid():N}";

    public LegacyOpenWorkImportTests()
    {
        using var db = Db();
        TestDb.SeedVatOptions(db);
        db.QuoteStatuses.AddRange(
            new QuoteStatus { Code = QuoteStatusCodes.Draft, Label = "Bozza", SortOrder = 1 },
            new QuoteStatus { Code = QuoteStatusCodes.SurveyDone, Label = "Sopralluogo fatto", SortOrder = 2 },
            new QuoteStatus { Code = QuoteStatusCodes.Confirmed, Label = "Confermato", SortOrder = 3, IsTerminal = true });
        db.RepairStatuses.AddRange(
            new RepairStatus { Code = RepairStatusCodes.New, Label = "New", SortOrder = 1 },
            new RepairStatus { Code = RepairStatusCodes.InProgress, Label = "In progress", SortOrder = 2 },
            new RepairStatus { Code = RepairStatusCodes.Closed, Label = "Closed", SortOrder = 3, IsTerminal = true });
        db.QuoteDepartments.AddRange(
            new QuoteDepartment { Code = QuoteDepartmentCodes.Store, Label = "Store" },
            new QuoteDepartment { Code = QuoteDepartmentCodes.Field, Label = "Field" });
        db.Clients.AddRange(new Client { Code = "C001", FullName = "Mario Rossi" }, new Client { Code = "C002", FullName = "Anna Bianchi" });
        var list = new ProductPriceList { Description = "Daikin 2027" };
        db.Products.AddRange(
            new Product { PriceList = list, Brand = "Daikin", Model = "RXM25", Category = ProductCategories.Outdoor, Price = 900m },
            new Product { PriceList = list, Brand = "Daikin", Model = "FTXM25", Category = ProductCategories.Indoor, Price = 400m },
            new Product { PriceList = list, Brand = "Daikin", Model = "Remote", Price = 40m });
        db.ServiceItems.Add(new ServiceItem { Name = "Labour", Price = 45m });
        db.ExtraTypes.Add(new ExtraType { Code = "SCAFFOLDING", Label = "Scaffolding", DefaultPrice = 150m });
        db.SaveChanges();
    }

    private AppDbContext Db(ITenantContext? tenant = null) => TestDb.Create(tenant, _database);

    private async Task<ImportReport> RunAsync(params (ImportKind Kind, string Csv)[] files) => await RunAsync(null, files);

    private async Task<ImportReport> RunAsync(ITenantContext? tenant, params (ImportKind Kind, string Csv)[] files)
    {
        await using var db = Db(tenant);
        return await new LegacyImporter(db).RunAsync(files.Select((f, i) => new ImportFile(f.Kind, $"file{i + 1}.csv", f.Csv)).ToList(), apply: true);
    }

    private static string Problems(ImportReport report) =>
        string.Join("\n", report.Files.SelectMany(f => f.Rejected).Select(r => $"{r.Line}: {r.Reason}"));

    private static (int, int, int) Counts(ImportFileReport file) => (file.Added, file.Updated, file.Unchanged);

    private const string Statuses = """
        kind;from;to
        quote;Da richiamare;SurveyDone
        quote;Venduto;Confermato
        repair;3;InProgress
        """;

    private const string Quotes = """
        number;client;date;status;status_date;department;vat;final_price;manual_discount;predisposed;installation_city
        12;C001;04/05/2026;Da richiamare;10/05/2026;field;Reduced10;3.450,00;-50;si;Lecco
        12/2;C001;2026-05-06 00:00:00;;;;;2990;;;
        13;C002;2026-05-07;Venduto;2026-06-01;;;1800;;;
        """;

    private const string QuoteLines = """
        number;price_list;brand;model;service_item;extra;quantity;unit_price
        12;Daikin 2027;daikin;RXM25;;;1;810,50
        12;Daikin 2027;Daikin;FTXM25;;;2;
        12;;;;labour;;3,5;40
        12;;;;;Scaffolding;;
        """;

    [Fact]
    public async Task Quotes_keep_their_number_date_price_and_mapped_status()
    {
        var report = await RunAsync((ImportKind.Statuses, Statuses), (ImportKind.Quotes, Quotes), (ImportKind.QuoteLines, QuoteLines));

        Assert.True(report.Applied, Problems(report));
        Assert.Equal((3, 0, 0), Counts(report.Files[1]));
        Assert.Contains("1 confirmed: the import queues no ERP order for them", report.Files[1].Notes);
        await using var db = Db();
        Assert.Empty(await db.ErpOrderExports.ToListAsync());
        var quotes = await db.Quotes.Include(q => q.Client).Include(q => q.StatusEvents).Include(q => q.Products).ThenInclude(p => p.Product)
            .Include(q => q.ServiceItems).Include(q => q.Extras).OrderBy(q => q.Number).ThenBy(q => q.Version).ToListAsync();
        var first = quotes[0];
        Assert.Equal((12, 1, 0, "C001", 3450m, -50m), (first.Number, first.Version, first.Revision, first.Client.Code, first.FinalPrice, first.ManualDiscount));
        Assert.Equal((QuoteDepartmentCodes.Field, VatCodes.Reduced10, true, "Lecco"), (first.Department, first.Vat, first.Predisposed, first.InstallationCity));
        Assert.Equal((Store.DefaultId, new DateTime(2026, 5, 4, 12, 0, 0, DateTimeKind.Utc)), (first.StoreId, first.CreatedAt));
        var surveyed = Assert.Single(first.StatusEvents);
        Assert.Equal((QuoteStatusCodes.SurveyDone, new DateTime(2026, 5, 10, 12, 0, 0, DateTimeKind.Utc), "import"),
            (surveyed.Status, surveyed.OccurredAt, surveyed.ChangedBy));

        // The lines: at the imported price, or the catalogue's where the file has none.
        Assert.Equal(
            [("FTXM25", ProductRole.InternalUnit, 2, 400m), ("RXM25", ProductRole.ExternalUnit, 1, 810.50m)],
            first.Products.OrderBy(p => p.Product.Model).Select(p => (p.Product.Model, p.Role, p.Quantity, p.DiscountedPrice)));
        Assert.Equal((3.5m, 40m), (first.ServiceItems.Single().Quantity, first.ServiceItems.Single().UnitPrice));
        Assert.Equal((1m, 150m), (first.Extras.Single().Quantity, first.Extras.Single().UnitPrice));

        // The second version is the client's alternative to the first.
        Assert.Equal((2, first.Id, QuoteStatusCodes.Draft, 0), (quotes[1].Version, quotes[1].ParentQuoteId!.Value, quotes[1].CurrentStatus, quotes[1].StatusEvents.Count));
        Assert.Equal(QuoteStatusCodes.Confirmed, quotes[2].CurrentStatus);

        // New quotes go on from the imported numbers.
        var next = new Quote { StoreId = Store.DefaultId, ClientId = quotes[2].ClientId };
        await new QuoteNumberingService(db).AssignNewNumberAsync(next);
        Assert.Equal(14, next.Number);
    }

    [Fact]
    public async Task Running_the_same_files_again_changes_nothing_and_a_changed_one_updates()
    {
        var files = new[] { (ImportKind.Statuses, Statuses), (ImportKind.Quotes, Quotes), (ImportKind.QuoteLines, QuoteLines) };
        await RunAsync(files);

        var again = await RunAsync(files);
        Assert.Equal((0, 0, 3), Counts(again.Files[1]));
        Assert.Equal((0, 0, 4), Counts(again.Files[2]));
        Assert.Empty(again.Files[1].Notes);

        var changed = await RunAsync(
            (ImportKind.Quotes, "number,version,final_price,status\n12,2,2890,SurveyDone"),
            (ImportKind.QuoteLines, "number,service_item,quantity\n12,Labour,5"));
        Assert.True(changed.Applied, Problems(changed));
        Assert.Equal(((0, 1, 0), (0, 1, 0)), (Counts(changed.Files[0]), Counts(changed.Files[1])));
        await using var db = Db();
        var second = await db.Quotes.Include(q => q.StatusEvents).SingleAsync(q => q.Number == 12 && q.Version == 2);
        Assert.Equal((2890m, QuoteStatusCodes.SurveyDone, 1), (second.FinalPrice, second.CurrentStatus, second.StatusEvents.Count));
        var labour = await db.QuoteServiceItems.SingleAsync();
        Assert.Equal((5m, 40m), (labour.Quantity, labour.UnitPrice)); // the price was not in the file: kept
    }

    [Fact]
    public async Task A_quote_confirmed_here_is_left_as_it_is()
    {
        await RunAsync((ImportKind.Statuses, Statuses), (ImportKind.Quotes, Quotes));
        await using (var db = Db())
        {
            (await db.Quotes.SingleAsync(q => q.Number == 12 && q.Version == 1)).CurrentStatus = QuoteStatusCodes.Confirmed;
            await db.SaveChangesAsync();
        }

        var report = await RunAsync((ImportKind.Statuses, Statuses), (ImportKind.Quotes, Quotes), (ImportKind.QuoteLines, "number,service_item\n12,Labour"));

        Assert.True(report.Applied, Problems(report));
        Assert.Equal((0, 0, 3), Counts(report.Files[1]));
        Assert.Equal(["line 2: quote 12/1 is confirmed here, left as it is"], report.Files[1].Notes);
        Assert.Equal(["line 2: quote 12/1 is confirmed here, left as it is"], report.Files[2].Notes);
        await using var check = Db();
        Assert.Equal(QuoteStatusCodes.Confirmed, (await check.Quotes.SingleAsync(q => q.Number == 12 && q.Version == 1)).CurrentStatus);
        Assert.Equal(0, await check.QuoteServiceItems.CountAsync());
    }

    [Fact]
    public async Task Rows_that_cannot_be_read_are_rejected_with_the_reason()
    {
        await RunAsync((ImportKind.Statuses, Statuses), (ImportKind.Quotes, Quotes));

        var report = await RunAsync(
            (ImportKind.Statuses, "kind,from,to\nquote,Perso,Lost\ninvoice,Pagata,Closed"),
            (ImportKind.Quotes, """
                number;client;date;status;vat;final_price
                A7;C001;2026-05-01;;;10
                20;C999;31/02/2026;Perso;IVA 22;cheap
                21;;;;;
                12/3;C002;2026-05-01;;;10
                22;C001;2026-05-01;;;10
                22/1;C001;2026-05-01;;;10
                """),
            (ImportKind.QuoteLines, """
                number;price_list;brand;model;service_item;quantity
                99;;;;Labour;1
                12;Daikin 2027;Daikin;Nope;;1
                12;Daikin 2027;Daikin;Remote;;1
                12;Daikin 2027;Daikin;RXM25;;1,5
                12;Daikin 2027;Daikin;RXM25;Labour;1
                12;;;;Helicopter;1
                12;;;;Labour;0
                """));

        Assert.False(report.Applied);
        Assert.Equal(
            [
                (2, "to: 'Lost' is not a quote status (Draft, SurveyDone, Confirmed)"),
                (3, "kind must be quote or repair, not 'invoice'"),
            ],
            report.Files[0].Rejected.Select(r => (r.Line, r.Reason)));
        Assert.Equal(
            [
                (2, "number 'A7' is not a quote number such as 12, 12/2 or 12/2.1 (version from 1, revision from 0)"),
                (3, "final_price: 'cheap' is not a number; client 'C999' does not exist: import it first, in a clients file before this one; "
                    + "date: '31/02/2026' is not a day such as 2026-05-31 or 31/05/2026; vat: 'IVA 22' is not one of " + string.Join(", ", VatCodesInOrder())
                    + "; status: 'Perso' is not one of Draft, SurveyDone, Confirmed: map it in a statuses file before this one"),
                (4, "client is required for a new quote; final_price is required for a new quote; date is required for a new quote"),
                (5, "number 12 belongs to client C001"),
                (7, "same number as line 6"),
            ],
            report.Files[1].Rejected.Select(r => (r.Line, r.Reason)));
        Assert.Equal(
            [
                (2, "quote 99/1 does not exist: import it first, in a quotes file before this one"),
                (3, "'Daikin Nope' is not in price list 'Daikin 2027'"),
                (4, "'Daikin Remote' has no category: say in the products file whether it is Outdoor or Indoor"),
                (5, "quantity of a unit must be a whole number"),
                (6, "name one thing: price_list, brand and model, or service_item, or extra"),
                (7, "service item 'Helicopter' does not exist: add it under Settings, Catalogue, Service items"),
                (8, "quantity: '0' is not a number above zero"),
            ],
            report.Files[2].Rejected.Select(r => (r.Line, r.Reason)));
    }

    private IEnumerable<string> VatCodesInOrder()
    {
        using var db = Db();
        return db.VatOptions.Where(v => v.Active).OrderBy(v => v.SortOrder).ThenBy(v => v.Code).Select(v => v.Code).ToList();
    }

    private const string Repairs = """
        client;date;description;type;status;brand;urgent;unit_count
        C001;2026-04-02;No cooling;Repair;3;Daikin;si;1
        C002;2026-04-03;Yearly check;Revision;;;;2
        """;

    private const string RepairLines = """
        client;date;description;service_item;quantity;unit_price
        C001;02/04/2026;no cooling;Labour;2;50
        """;

    [Fact]
    public async Task Repairs_are_told_apart_by_client_day_and_description()
    {
        var files = new[] { (ImportKind.Statuses, Statuses), (ImportKind.Repairs, Repairs), (ImportKind.RepairLines, RepairLines) };
        var report = await RunAsync(files);

        Assert.True(report.Applied, Problems(report));
        await using (var db = Db())
        {
            var repairs = await db.Repairs.Include(r => r.Client).Include(r => r.ServiceItems).Include(r => r.StatusEvents).OrderBy(r => r.InsertedAt).ToListAsync();
            Assert.Equal(
                [("C001", "No cooling", RepairType.Repair, RepairStatusCodes.InProgress, true), ("C002", "Yearly check", RepairType.Revision, RepairStatusCodes.New, false)],
                repairs.Select(r => (r.Client.Code, r.Description, r.Type, r.Status, r.Urgent)));
            Assert.Equal((2m, 50m), (repairs[0].ServiceItems.Single().Quantity, repairs[0].ServiceItems.Single().UnitPrice));
            Assert.Equal((RepairStatusCodes.InProgress, repairs[0].InsertedAt), (repairs[0].StatusEvents.Single().Status, repairs[0].StatusEvents.Single().OccurredAt));

            repairs[0].Status = RepairStatusCodes.Closed;
            await db.SaveChangesAsync();
        }

        // Closed here since: the file still says it is in progress, and that no longer counts.
        var again = await RunAsync(files);
        Assert.Equal(((0, 0, 2), (0, 0, 1)), (Counts(again.Files[1]), Counts(again.Files[2])));
        Assert.EndsWith("is closed here, left as it is", Assert.Single(again.Files[1].Notes));
        Assert.Empty(again.Files[2].Notes);
        await using var check = Db();
        Assert.Equal(1, await check.Repairs.CountAsync(r => r.Status == RepairStatusCodes.Closed));
    }

    [Fact]
    public async Task Quotes_land_in_the_store_chosen_where_the_same_number_is_free()
    {
        await using (var db = Db())
        {
            db.Stores.Add(new Store { Id = 5, TenantId = Tenant.DefaultId, Name = "Branch" });
            await db.SaveChangesAsync();
        }
        const string file = "number,client,date,final_price\n12,C001,2026-05-04,100";
        await RunAsync((ImportKind.Quotes, file));

        var branch = await RunAsync(FixedTenantContext.For(Tenant.DefaultId, [Store.DefaultId, 5], 5), (ImportKind.Quotes, file));

        Assert.Equal((1, 0, 0), Counts(branch.Files[0]));
        await using var both = Db(FixedTenantContext.For(Tenant.DefaultId, [Store.DefaultId, 5]));
        Assert.Equal([Store.DefaultId, 5], (await both.Quotes.OrderBy(q => q.StoreId).ToListAsync()).Select(q => q.StoreId));
    }

    [Fact]
    public async Task What_an_import_changes_is_an_edit_to_whoever_has_it_open()
    {
        async Task<Dictionary<string, Guid>> VersionsAsync()
        {
            await using var db = Db();
            var all = await db.Clients.Select(c => new { Key = c.Code, c.ConcurrencyToken })
                .Concat(db.Quotes.Select(q => new { Key = "quote", q.ConcurrencyToken })).ToListAsync();
            return all.ToDictionary(x => x.Key, x => x.ConcurrencyToken);
        }

        const string quote = "number;client;date;status;department;vat;final_price\n31;C001;2026-05-04;Draft;Store;Exempt;900\n";
        const string line = "number;price_list;brand;model;quantity;unit_price\n31;Daikin 2027;Daikin;RXM25;1;900\n";
        Assert.Equal("", Problems(await RunAsync((ImportKind.Quotes, quote))));
        var before = await VersionsAsync();

        Assert.Equal("", Problems(await RunAsync((ImportKind.Clients, "code;full_name;city\nC001;Mario Rossi;Como\nC002;Anna Bianchi;\n"), (ImportKind.QuoteLines, line))));

        var after = await VersionsAsync();
        Assert.NotEqual(before["C001"], after["C001"]);
        Assert.Equal(before["C002"], after["C002"]); // nothing about her changed
        Assert.NotEqual(before["quote"], after["quote"]); // only its lines
    }
}
