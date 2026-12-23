using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>The quote form's product pickers: searched, bounded, and loaded by id.</summary>
public class ProductLookupTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly Product _daikin25;
    private readonly Product _retired;

    public ProductLookupTests()
    {
        var list = TestDb.AddPriceList(_db, 10m);
        Product Add(string brand, string model, string category, bool active = true, string? ean = null)
        {
            var product = new Product { PriceList = list, Brand = brand, Model = model, Category = category, Price = 100m, Active = active, Ean = ean };
            _db.Products.Add(product);
            return product;
        }

        _daikin25 = Add("Daikin", "FTXM25A", ProductCategories.Indoor, ean: "8001234567890");
        Add("Daikin", "FTXM35A", ProductCategories.Indoor);
        Add("Daikin", "RXM25A", ProductCategories.Outdoor);
        Add("Mitsubishi Electric", "MSZ-LN25VG", ProductCategories.Indoor);
        _retired = Add("Daikin", "FTXA25B", ProductCategories.Indoor, active: false);
        for (var i = 0; i < 60; i++)
        {
            Add("Zeta", $"Z{i:00}", ProductCategories.Indoor);
        }
        _db.SaveChanges();
    }

    private Task<List<ProductDto>> Find(ProductLookupQuery query) => new LookupService(_db).GetProductsAsync(query);

    [Fact]
    public async Task Every_word_must_match_the_brand_model_or_ean_of_an_active_unit_of_the_category()
    {
        var found = await Find(new() { Category = ProductCategories.Indoor, Search = "daikin 25" });
        Assert.Equal(["FTXM25A"], found.Select(p => p.Model));

        Assert.Equal(["FTXM25A", "RXM25A"], (await Find(new() { Search = "DAIKIN  25" })).Select(p => p.Model));
        Assert.Equal(["FTXM25A"], (await Find(new() { Search = "4567" })).Select(p => p.Model));
        Assert.Equal([10m], (await Find(new() { Search = "ftxm25" })).Single().DiscountTiers.Select(t => t.Percentage));
    }

    [Fact]
    public async Task A_page_is_bounded_by_default_and_by_the_largest_limit()
    {
        Assert.Equal(ProductLookupQuery.DefaultLimit, (await Find(new())).Count);
        Assert.Equal(3, (await Find(new() { Limit = 3 })).Count);
        Assert.Equal(64, (await Find(new() { Limit = 10_000 })).Count); // every active unit, under the cap of 200
        Assert.Single(await Find(new() { Limit = 0 }));
        Assert.Equal(["Daikin", "Daikin", "Daikin"], (await Find(new() { Limit = 3 })).Select(p => p.Brand)); // brand, then model
    }

    [Fact]
    public async Task Within_searches_among_the_units_given_and_still_skips_retired_ones()
    {
        var outdoor = (await Find(new() { Search = "RXM25A" })).Single().Id;
        int[] within = [_retired.Id, _daikin25.Id, outdoor];

        Assert.Equal(["FTXM25A"], (await Find(new() { Within = within, Category = ProductCategories.Indoor })).Select(p => p.Model));
        Assert.Equal(["FTXM25A", "RXM25A"], (await Find(new() { Within = within, Search = "daikin" })).Select(p => p.Model));
        Assert.Empty(await Find(new() { Within = within, Search = "mitsubishi" }));
        Assert.Equal(ProductLookupQuery.DefaultLimit, (await Find(new() { Within = [] })).Count);
    }

    [Fact]
    public async Task Ids_load_exactly_those_units_even_retired_ones()
    {
        var found = await Find(new() { Ids = [_retired.Id, _daikin25.Id, _daikin25.Id], Category = ProductCategories.Outdoor, Search = "nothing" });

        Assert.Equal(["FTXA25B", "FTXM25A"], found.Select(p => p.Model)); // by brand and model, category and search ignored
        Assert.False(found.Single(p => p.Id == _retired.Id).Active);
    }
}
