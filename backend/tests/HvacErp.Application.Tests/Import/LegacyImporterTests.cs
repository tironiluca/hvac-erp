using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Import;

namespace HvacErp.Application.Tests.Import;

/// <summary>
/// The legacy importer: CSV as spreadsheets export it, a dry run by default, repeatable runs that
/// update by key and never erase, and no write while any row is rejected.
/// </summary>
public class LegacyImporterTests
{
    private readonly string _database = $"import-{Guid.NewGuid():N}";

    private AppDbContext Db() => TestDb.Create(databaseName: _database);

    private async Task<ImportReport> RunAsync(bool apply, params (ImportKind Kind, string Csv)[] files)
    {
        await using var db = Db();
        return await new LegacyImporter(db).RunAsync(
            files.Select((f, i) => new ImportFile(f.Kind, $"file{i + 1}.csv", f.Csv)).ToList(), apply);
    }

    private const string Clients = """
        code;full_name;city;phone;source;referred_by;legacy_id
        C001;Mario Rossi;Milano;02 1234;Website;C002;77
        C002;"Bianchi; Anna";Roma;;Website;;78
        """;

    [Fact]
    public void Csv_reads_semicolons_quotes_line_breaks_and_a_byte_order_mark()
    {
        var table = CsvTable.Parse("\uFEFFcode,note\r\nA1,\"one, \"\"two\"\"\nthree\"\r\n\r\nA2 , plain \r\n");

        Assert.Equal(',', table.Delimiter);
        Assert.Equal(["code", "note"], table.Header);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal((2, "A1", "one, \"two\"\nthree"), (table.Rows[0].Line, table.Rows[0][0], table.Rows[0][1]));
        Assert.Equal((5, "A2", "plain"), (table.Rows[1].Line, table.Rows[1][0], table.Rows[1][1]));
        Assert.Equal(';', CsvTable.Parse("a;b,c\n1;2").Delimiter);
        Assert.Throws<FormatException>(() => CsvTable.Parse("a\n\"open"));
    }

    [Theory]
    [InlineData("1234.50", "1234.50")]
    [InlineData("1234,50", "1234.50")]
    [InlineData("1.234,50", "1234.50")]
    [InlineData("1,234.50", "1234.50")]
    [InlineData("€ 1 234,5", "1234.5")]
    [InlineData("-3", "-3")]
    public void Numbers_take_either_decimal_separator(string raw, string expected)
    {
        Assert.True(CsvTable.TryDecimal(raw, out var value));
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), value);
    }

    [Fact]
    public async Task A_dry_run_reports_and_writes_nothing()
    {
        var report = await RunAsync(apply: false, (ImportKind.Clients, Clients));

        var file = Assert.Single(report.Files);
        Assert.Equal((2, 0, 0), (file.Added, file.Updated, file.Unchanged));
        Assert.Empty(file.Rejected);
        Assert.Equal(["legacy_id"], file.IgnoredColumns);
        Assert.Contains(file.Notes, n => n.Contains("'Website'"));
        Assert.False(report.Applied);
        await using var db = Db();
        Assert.Equal(0, await db.Clients.CountAsync());
        Assert.Equal(0, await db.ClientSources.CountAsync());
    }

    [Fact]
    public async Task Applying_adds_clients_with_one_new_source_and_a_referral_further_down_the_file()
    {
        var report = await RunAsync(apply: true, (ImportKind.Clients, Clients));

        Assert.True(report.Applied);
        await using var db = Db();
        var clients = await db.Clients.Include(c => c.Source).Include(c => c.ReferredByClient).OrderBy(c => c.Code).ToListAsync();
        Assert.Equal(["Mario Rossi", "Bianchi; Anna"], clients.Select(c => c.FullName));
        Assert.Equal("C002", clients[0].ReferredByClient?.Code);
        Assert.Null(clients[1].Phone);
        Assert.Equal("Website", Assert.Single(await db.ClientSources.ToListAsync()).Description);
        Assert.All(clients, c => Assert.Equal("Website", c.Source?.Description));
    }

    [Fact]
    public async Task Running_again_updates_by_code_and_an_empty_cell_keeps_the_value()
    {
        await RunAsync(apply: true, (ImportKind.Clients, Clients));

        var again = await RunAsync(apply: true, (ImportKind.Clients, Clients));
        Assert.Equal((0, 0, 2), (again.Files[0].Added, again.Files[0].Updated, again.Files[0].Unchanged));

        var changed = await RunAsync(apply: true, (ImportKind.Clients, """
            Code,Full Name,City,Phone
            c001,Mario Rossi,Torino,
            """));
        Assert.Equal((0, 1, 0), (changed.Files[0].Added, changed.Files[0].Updated, changed.Files[0].Unchanged));

        await using var db = Db();
        var mario = await db.Clients.Include(c => c.Source).SingleAsync(c => c.Code == "C001");
        Assert.Equal(("Torino", "02 1234", "Website"), (mario.City, mario.Phone, mario.Source?.Description));
    }

    [Fact]
    public async Task A_client_merged_into_another_stays_merged_and_their_rows_go_to_the_one_that_stayed()
    {
        await RunAsync(apply: true, (ImportKind.Clients, Clients));
        await using (var db = Db())
        {
            // C002 was merged into C001, which it had referred.
            var kept = await db.Clients.SingleAsync(c => c.Code == "C001");
            (kept.ReferredByClientId, kept.City) = (null, "Monza");
            db.Clients.Remove(await db.Clients.SingleAsync(c => c.Code == "C002"));
            db.ClientFormerCodes.Add(new ClientFormerCode { ClientId = kept.Id, Code = "C002" });
            await db.SaveChangesAsync();
        }

        var report = await RunAsync(apply: true, (ImportKind.Clients, "code;full_name;city;referred_by\nC001;Mario Rossi;Milano;C002\nC002;Anna Bianchi;Roma;\nC003;Luca Neri;Como;C002"));

        Assert.True(report.Applied);
        Assert.Equal((1, 1, 1), (report.Files[0].Added, report.Files[0].Updated, report.Files[0].Unchanged));
        Assert.Contains(report.Files[0].Notes, n => n.Contains("merged into others: C002"));
        await using var after = Db();
        var clients = await after.Clients.Include(c => c.ReferredByClient).OrderBy(c => c.Code).ToListAsync();
        Assert.Equal(["C001 Milano ", "C003 Como C001"], clients.Select(c => $"{c.Code} {c.City} {c.ReferredByClient?.Code}"));
    }

    [Fact]
    public async Task Any_rejected_row_blocks_the_whole_run_and_says_why()
    {
        var report = await RunAsync(apply: true, (ImportKind.Clients, $"""
            code;full_name;referred_by
            C001;Fine client;
            C001;Same code;
            ;No code;
            {new string('X', 21)};Code too long;
            C004;;
            C005;Referred by a stranger;C999
            """));

        var file = report.Files[0];
        Assert.False(report.Applied);
        Assert.Equal(1, file.Added);
        Assert.Equal(
            [
                (3, "same code as line 2"),
                (4, "code missing"),
                (5, "code is longer than 20 characters"),
                (6, "full_name is required for a new client"),
                (7, "referred_by 'C999' is not a client code in the file or the database"),
            ],
            file.Rejected.Select(r => (r.Line, r.Reason)));
        await using var db = Db();
        Assert.Equal(0, await db.Clients.CountAsync());
    }

    [Fact]
    public async Task A_file_without_its_key_column_is_rejected_whole()
    {
        var report = await RunAsync(apply: true, (ImportKind.Products, "brand,model,price\nDaikin,X,100"));

        Assert.Equal("the header has no pricelist column", Assert.Single(report.Files[0].Rejected).Reason.Replace("_", ""));
    }

    private const string PriceLists = """
        description,vat,markup,discount_tiers
        Daikin 2027,22,"1,35",10|5
        """;

    private const string Products = """
        price_list;brand;model;category;price;max_btu;is_hydronic;wifi
        Daikin 2027;Daikin;FTXM25;indoor;1.234,50;9000;no;si
        Daikin 2027;Daikin;RXM25;OUTDOOR;899;;;
        """;

    [Fact]
    public async Task Products_can_name_a_price_list_imported_in_the_same_run()
    {
        var report = await RunAsync(apply: true, (ImportKind.PriceLists, PriceLists), (ImportKind.Products, Products));

        Assert.True(report.Applied, string.Join("; ", report.Files.SelectMany(f => f.Rejected).Select(r => r.Reason)));
        await using var db = Db();
        var list = await db.ProductPriceLists.Include(p => p.DiscountTiers).SingleAsync();
        Assert.Equal((22m, 1.35m), (list.Vat, list.Markup));
        Assert.Equal([10m, 5m], list.DiscountTiers.OrderBy(t => t.TierOrder).Select(t => t.Percentage));
        var units = await db.Products.OrderBy(p => p.Model).ToListAsync();
        Assert.Equal(
            [("FTXM25", ProductCategories.Indoor, 1234.50m, (decimal?)9000m, true), ("RXM25", ProductCategories.Outdoor, 899m, null, false)],
            units.Select(p => (p.Model, p.Category!, p.Price, p.MaxBtu, p.Wifi)));
        Assert.All(units, p => Assert.Equal(list.Id, p.PriceListId));
        Assert.All(units, p => Assert.True(p.Active));
    }

    [Fact]
    public async Task A_second_catalogue_run_changes_only_what_differs()
    {
        await RunAsync(apply: true, (ImportKind.PriceLists, PriceLists), (ImportKind.Products, Products));

        var report = await RunAsync(apply: true,
            (ImportKind.PriceLists, "description,discount_tiers\nDaikin 2027,10|5|2"),
            (ImportKind.Products, Products.Replace("899", "949")));

        Assert.Equal((0, 1, 0), (report.Files[0].Added, report.Files[0].Updated, report.Files[0].Unchanged));
        Assert.Equal((0, 1, 1), (report.Files[1].Added, report.Files[1].Updated, report.Files[1].Unchanged));
        await using var db = Db();
        Assert.Equal([10m, 5m, 2m], (await db.ProductPriceLists.Include(p => p.DiscountTiers).SingleAsync())
            .DiscountTiers.OrderBy(t => t.TierOrder).Select(t => t.Percentage));
        Assert.Equal(3, await db.PriceListDiscountTiers.CountAsync());
        Assert.Equal(949m, (await db.Products.SingleAsync(p => p.Model == "RXM25")).Price);
        Assert.Equal(22m, (await db.ProductPriceLists.SingleAsync()).Vat); // not in the file: kept
    }

    [Fact]
    public async Task Catalogue_rows_are_checked_before_anything_is_written()
    {
        var report = await RunAsync(apply: true, (ImportKind.Products, """
            price_list,brand,model,category,price,stock
            Unknown list,Daikin,A,Outdoor,100,1
            """), (ImportKind.PriceLists, PriceLists), (ImportKind.Products, """
            price_list,brand,model,category,price,stock
            Daikin 2027,Daikin,B,Rooftop,100,1
            Daikin 2027,Daikin,C,Outdoor,,1
            Daikin 2027,Daikin,D,Outdoor,cheap,1.5
            """));

        Assert.False(report.Applied);
        Assert.Equal("price list 'Unknown list' does not exist: import it first, in a price-lists file before this one",
            Assert.Single(report.Files[0].Rejected).Reason);
        Assert.Equal(
            [
                (2, "category must be Outdoor or Indoor, not 'Rooftop'"),
                (3, "price is required for a new product"),
                (4, "price: 'cheap' is not a number; stock: '1.5' is not a whole number"),
            ],
            report.Files[2].Rejected.Select(r => (r.Line, r.Reason)));
        await using var db = Db();
        Assert.Equal(0, await db.ProductPriceLists.CountAsync());
    }
}
