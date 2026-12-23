using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>What the Admin enters about the indoor units an outdoor one takes.</summary>
public class UnitMatrixServiceTests
{
    private readonly AppDbContext _db = TestDb.Create(user: new FakeCurrentUser("admin@example.com"));
    private readonly UnitMatrixService _sut;
    private readonly Product _outdoor, _small, _large;

    public UnitMatrixServiceTests()
    {
        var list = TestDb.AddPriceList(_db);
        _outdoor = Add("Out", ProductCategories.Outdoor);
        _small = Add("In 25", ProductCategories.Indoor);
        _large = Add("In 35", ProductCategories.Indoor);
        _db.SaveChanges();
        _sut = new UnitMatrixService(_db, new FakeCurrentUser("admin@example.com"));

        Product Add(string model, string category)
        {
            var product = TestDb.AddProduct(_db, list, 100m);
            (product.Model, product.Category) = (model, category);
            return product;
        }
    }

    private UpdateUnitMatrixRequest Request(params string[] combinations) => new(
        3, " Data book 2026, p. 12 ", [new(_large.Id, " 35 "), new(_small.Id, "25")], [.. combinations.Select(c => new MatrixCombinationDto(c, null, null))]);

    [Fact]
    public async Task What_was_entered_is_read_back_written_one_way()
    {
        Assert.Empty((await _sut.GetAsync(_outdoor.Id)).IndoorUnits);

        var saved = await _sut.UpdateAsync(_outdoor.Id, Request("35 + 25") with { Combinations = [new("35 + 25", 6m, 7.2m), new("25+25", null, null)] });

        Assert.Equal((3, "Data book 2026, p. 12"), (saved.MaxIndoorUnits, saved.Source));
        Assert.Equal([("In 25", "25"), ("In 35", "35")], saved.IndoorUnits.Select(u => (u.Model, u.Size!)));
        Assert.Equal([new("25+35", 6m, 7.2m), new("25+25", null, null)], saved.Combinations);
        var row = Assert.Single(await _sut.ListAsync());
        Assert.Equal((_outdoor.Id, 2, 2, "admin@example.com"), (row.ProductId, row.IndoorUnits, row.Combinations, row.UpdatedBy));
    }

    [Fact]
    public async Task Saving_again_replaces_it_and_the_audit_log_names_what_came_and_went()
    {
        await _sut.UpdateAsync(_outdoor.Id, Request("25+25", "25+35"));
        var before = await _db.AuditEntries.CountAsync();

        var saved = await _sut.UpdateAsync(_outdoor.Id, new(2, null, [new(_small.Id, "25")], [new("25+25", 5m, null)]));

        Assert.Equal((2, null), (saved.MaxIndoorUnits, saved.Source));
        Assert.Equal(_small.Id, Assert.Single(saved.IndoorUnits).ProductId);
        Assert.Equal(new("25+25", 5m, null), Assert.Single(saved.Combinations));
        // The unit that went, and the number and source of the matrix; the unit that stayed is not mentioned.
        Assert.Equal(["MatrixIndoorUnit Deleted", "OutdoorUnitMatrix Updated"],
            (await _db.AuditEntries.OrderBy(e => e.Id).Skip(before).ToListAsync()).Select(e => $"{e.Entity} {e.Action}").Order());

        await _sut.DeleteAsync(_outdoor.Id);
        Assert.Empty((await _sut.GetAsync(_outdoor.Id)).IndoorUnits);
        Assert.Empty(await _sut.ListAsync());
        await _sut.DeleteAsync(_outdoor.Id); // nothing left to remove
    }

    public static TheoryData<string> Wrong => ["no units", "outdoor", "twice", "no size", "size", "zero", "too long", "same", "empty", "capacity"];

    [Theory]
    [MemberData(nameof(Wrong))]
    public async Task What_makes_no_sense_is_refused(string what)
    {
        var good = Request("25+35");
        var request = what switch
        {
            "no units" => good with { IndoorUnits = [] },
            "outdoor" => good with { IndoorUnits = [new(_outdoor.Id, "25")] },
            "twice" => good with { IndoorUnits = [new(_small.Id, "25"), new(_small.Id, "35")] },
            "no size" => good with { IndoorUnits = [new(_small.Id, " ")] },
            "size" => good with { IndoorUnits = [new(_small.Id, "25/35")] },
            "zero" => good with { MaxIndoorUnits = 0 },
            "too long" => Request("25+25+25+25"),
            "same" => Request("25+35", "35+25"),
            "empty" => Request("25+"),
            _ => good with { Combinations = [new("25+35", -1m, null)] },
        };

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.UpdateAsync(_outdoor.Id, request));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.UpdateAsync(_small.Id, good)); // not an outdoor unit
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.UpdateAsync(999, good));
        Assert.Empty(await _sut.ListAsync());
    }

    [Fact]
    public async Task Without_combinations_a_unit_needs_no_size()
    {
        var saved = await _sut.UpdateAsync(_outdoor.Id, new(null, null, [new(_small.Id, null)], []));
        Assert.Null(Assert.Single(saved.IndoorUnits).Size);
    }
}
