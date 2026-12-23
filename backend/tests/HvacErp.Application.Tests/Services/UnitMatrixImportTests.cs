using System.Text;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Import;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>What outdoor units take, read from a file: a dry run says what changes, and all of it is saved or nothing.</summary>
public class UnitMatrixImportTests
{
    private const string File = """
        brand;outdoor;indoor;size;combination;cooling_kw;heating_kw;max_indoor_units;source;note
        Acme;3M68;FT25;25;25+25;5,2;6;3;Book 2026, p. 12;x
        ;;Comfort FT35;35;35+25;6.0;;;Book 2026, p. 13;
        ;2M50;ft-25;25;;;;2;;
        """;

    private readonly string _database = $"matrix-import-{Guid.NewGuid():N}";
    private readonly Product _three, _two, _small, _large;

    public UnitMatrixImportTests()
    {
        using var db = Db();
        var list = TestDb.AddPriceList(db);
        _three = Add(db, list, "Multi 3M68", ProductCategories.Outdoor);
        _two = Add(db, list, "Multi 2M50", ProductCategories.Outdoor);
        _small = Add(db, list, "Comfort FT25", ProductCategories.Indoor);
        _large = Add(db, list, "Comfort FT35", ProductCategories.Indoor);
        db.SaveChanges();
    }

    private static Product Add(AppDbContext db, ProductPriceList list, string model, string category, string brand = "Acme")
    {
        var product = TestDb.AddProduct(db, list, 100m);
        (product.Brand, product.Model, product.Category) = (brand, model, category);
        return product;
    }

    private AppDbContext Db() => TestDb.Create(databaseName: _database, user: new FakeCurrentUser("admin@example.com"));

    private async Task<UnitMatrixImportDto> Import(string csv, bool apply = true)
    {
        await using var db = Db();
        return await new UnitMatrixService(db, new FakeCurrentUser("admin@example.com")).ImportAsync(new MemoryStream(Encoding.UTF8.GetBytes(csv)), apply);
    }

    private async Task<UnitMatrixDto> Stored(Product outdoor)
    {
        await using var db = Db();
        return await new UnitMatrixService(db, new FakeCurrentUser("admin@example.com")).GetAsync(outdoor.Id);
    }

    [Fact]
    public async Task A_dry_run_says_what_it_would_do_and_a_second_run_changes_nothing()
    {
        var dry = await Import(File, apply: false);

        Assert.False(dry.Applied);
        Assert.Empty(dry.Problems);
        Assert.Equal(["note"], dry.IgnoredColumns);
        Assert.Equal(
            [
                new(_three.Id, "Acme", "Multi 3M68", true, new(2, 0, 0), new(2, 0, 0), false),
                new(_two.Id, "Acme", "Multi 2M50", true, new(1, 0, 0), new(0, 0, 0), false),
            ], dry.OutdoorUnits);
        Assert.Empty((await Stored(_three)).IndoorUnits);

        Assert.True((await Import(File)).Applied);
        var three = await Stored(_three);
        Assert.Equal((3, "Book 2026, p. 12; Book 2026, p. 13"), (three.MaxIndoorUnits, three.Source));
        Assert.Equal([(_small.Id, "25"), (_large.Id, "35")], three.IndoorUnits.Select(u => (u.ProductId, u.Size!)));
        Assert.Equal([new("25+25", 5.2m, 6m), new("25+35", 6m, null)], three.Combinations);
        Assert.Equal(2, (await Stored(_two)).MaxIndoorUnits);

        await using var db = Db();
        var saved = await db.OutdoorUnitMatrices.Select(m => m.UpdatedAt).ToListAsync();
        var again = await Import(File);
        Assert.True(again.Applied);
        Assert.All(again.OutdoorUnits, u => Assert.Equal((false, new(0, 0, 0), new(0, 0, 0), false), (u.IsNew, u.IndoorUnits, u.Combinations, u.DetailsChanged)));
        Assert.Equal(saved, await db.OutdoorUnitMatrices.AsNoTracking().Select(m => m.UpdatedAt).ToListAsync());
    }

    [Fact]
    public async Task What_the_file_does_not_mention_stays()
    {
        await Import(File);

        var changed = Assert.Single((await Import("outdoor,combination,cooling_kw\n3M68,25+25,5.5\n,35+35,7")).OutdoorUnits);
        Assert.Equal((new(0, 0, 0), new(1, 1, 1), false), (changed.IndoorUnits, changed.Combinations, changed.DetailsChanged));
        var three = await Stored(_three);
        Assert.Equal((3, 2), (three.MaxIndoorUnits, three.IndoorUnits.Count));
        Assert.Equal([new("25+25", 5.5m, null), new("35+35", 7m, null)], three.Combinations);

        var fewer = Assert.Single((await Import("outdoor,indoor,size,max_indoor_units\n3M68,FT35,35,2")).OutdoorUnits);
        Assert.Equal((new(0, 0, 1), true), (fewer.IndoorUnits, fewer.DetailsChanged));
        Assert.Equal(1, (await Stored(_two)).IndoorUnits.Count);
    }

    [Fact]
    public async Task One_problem_in_the_file_keeps_all_of_it_out()
    {
        var report = await Import("""
            outdoor;indoor;size;combination;cooling_kw;max_indoor_units
            ;FT25;25;;;
            Nothing;FT25;25;;;
            ;FT35;35;;;
            FT25;FT25;25;;;
            3M68;FT25;25;25+25;much;3
            ;FT25;25;25 + 25;;4
            ;FT99;;25/35;;many
            ;;35;;5;
            2M50;FT25;;25+25;;
            """);

        Assert.False(report.Applied);
        Assert.Equal(
            [
                (2, "No outdoor unit is named here or above."),
                (3, "Nothing is not in the catalogue."),
                (5, "FT25 is not an outdoor unit."),
                (6, "'much' is not a capacity in kW."),
                (7, "Acme Comfort FT25 is already listed for Acme Multi 3M68."),
                (7, "The combination 25+25 is already listed for Acme Multi 3M68."),
                (7, "Acme Multi 3M68 takes 3 indoor units at most further up, and 4 here."),
                (8, "Acme FT99 is not in the catalogue."),
                (8, "'25/35' is not a size: up to 10 letters, digits and points, such as 25."),
                (8, "'many' is not a number of indoor units."),
                (9, "A size needs the indoor unit it is of."),
                (9, "A capacity needs the combination it is of."),
                (10, "Acme Multi 2M50: Give the size of Acme Comfort FT25, as the combinations write it."),
            ], report.Problems.Select(p => (p.Line, p.Message)));
        Assert.Equal(report.Problems.Count, report.ProblemCount);
        Assert.Empty((await Stored(_three)).IndoorUnits);
    }

    [Fact]
    public async Task A_unit_in_two_price_lists_is_one_unit_and_an_unclear_name_is_asked_about()
    {
        Product threeAgain, smallAgain;
        await using (var db = Db())
        {
            var other = TestDb.AddPriceList(db);
            threeAgain = Add(db, other, "Multi 3M68", ProductCategories.Outdoor);
            smallAgain = Add(db, other, "Comfort FT25", ProductCategories.Indoor);
            Add(db, other, "Silent FT35", ProductCategories.Indoor);
            Add(db, other, "FT40", ProductCategories.Indoor, brand: "Other");
            await db.SaveChangesAsync();
        }

        var report = await Import("outdoor;indoor_brand;indoor\n3M68;;FT25\n;other;FT40");
        Assert.True(report.Applied);
        Assert.Equal([_three.Id, threeAgain.Id], report.OutdoorUnits.Select(u => u.ProductId));
        foreach (var outdoor in new[] { _three, threeAgain })
        {
            Assert.Equal([_small.Id, smallAgain.Id], (await Stored(outdoor)).IndoorUnits.Where(u => u.Brand == "Acme").Select(u => u.ProductId));
        }

        var unclear = await Import("outdoor;indoor\n3M68;FT35");
        Assert.Equal("Acme FT35 can be Acme Comfort FT35 or Acme Silent FT35: write its whole model.", Assert.Single(unclear.Problems).Message);
        Assert.True((await Import("outdoor;indoor\n3M68;Silent FT35")).Applied);
    }

    [Fact]
    public async Task A_workbook_works_too_and_a_file_without_columns_or_rows_does_not()
    {
        await using var db = Db();
        var sut = new UnitMatrixService(db, new FakeCurrentUser("admin@example.com"));
        var workbook = UploadedTableTests.Workbook("""
            <row r="1"><c r="A1" t="str"><v>Outdoor</v></c><c r="B1" t="str"><v>Indoor</v></c><c r="C1" t="str"><v>Size</v></c></row>
            <row r="2"><c r="A2" t="str"><v>3M68</v></c><c r="B2" t="str"><v>FT25</v></c><c r="C2"><v>25</v></c></row>
            """);
        Assert.True((await sut.ImportAsync(new MemoryStream(workbook), apply: true)).Applied);
        Assert.Equal("25", Assert.Single((await Stored(_three)).IndoorUnits).Size);

        Assert.Contains("'outdoor'", (await Assert.ThrowsAsync<BusinessRuleException>(() => Import("a;b\n1;2"))).Message);
        Assert.Equal("The file has no rows.", Assert.Single((await Import("outdoor;indoor")).Problems).Message);
    }
}
