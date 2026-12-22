using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>
/// The catalogue's products for the Admin: every field kept as entered, one brand and model per price
/// list, retired rather than deleted once a quote names them, and a photo kept as a private file.
/// </summary>
public class ProductAdminTests
{
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01];
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D];

    private readonly AppDbContext _db = TestDb.Create(databaseName: $"products-{Guid.NewGuid():N}");
    private readonly FakeStorage _storage = new();
    private readonly ProductAdminService _sut;
    private readonly ProductPriceList _retail;
    private readonly ProductPriceList _promo;

    public ProductAdminTests()
    {
        _retail = new ProductPriceList { Description = "Retail" };
        _promo = new ProductPriceList { Description = "Promo" };
        _db.ProductPriceLists.AddRange(_retail, _promo);
        _db.SaveChanges();
        _sut = new ProductAdminService(_db, _storage);
    }

    private UpsertProductRequest Outdoor(string brand = "Daikin", string model = "RXF35", decimal price = 900m) =>
        new(_retail.Id, brand, model, ProductCategories.Outdoor, price);

    [Fact]
    public async Task Every_field_is_kept_as_entered_text_trimmed_and_blanks_empty()
    {
        var request = new UpsertProductRequest(
            _retail.Id, " Daikin ", " RXF35 ", "outdoor", 900.50m, Ean: "4548848000000", PricePrepared: 850m, PriceNotPrepared: 950m,
            IsHydronic: true, HydronicPrice: 990m, ExtraPrice: 20m, MaxBtu: 12000m, Power: 3.5m, MaxLiters: 1.2m, RefrigerantGas: "R32",
            CoolingClass: "A++", HeatingClass: "A+", NoiseLevel: "19 dB", Wifi: true, Color: "White", Dimensions: "80x30x20",
            Filters: "Titanium", Accessories: "  ", RefWarranty: "3 years", CoverCode: "C1", Stock: 4, StockNotes: "Two reserved", Location: "A3");

        var created = await _sut.CreateAsync(request);

        Assert.Equal(new ProductAdminDto(
            created.Id, _retail.Id, "Retail", "Daikin", "RXF35", ProductCategories.Outdoor, "4548848000000", 900.50m, 850m, 950m,
            true, 990m, 20m, 12000m, 3.5m, 1.2m, "R32", "A++", "A+", "19 dB", true, "White", "80x30x20", "Titanium", null, "3 years", "C1",
            4, "Two reserved", "A3", HasPhoto: false, Active: true), created);

        var edited = await _sut.UpdateAsync(created.Id, Outdoor() with { PriceListId = _promo.Id, Active = false });
        Assert.Equal(("Promo", 900m, null, null, false), (edited.PriceList, edited.Price, edited.PricePrepared, edited.RefrigerantGas, edited.Active));
    }

    [Fact]
    public async Task Each_change_of_a_price_is_dated_and_other_changes_are_not()
    {
        var product = await _sut.CreateAsync(Outdoor(price: 900m));
        await _sut.UpdateAsync(product.Id, Outdoor(price: 900.00m) with { Stock = 3, Color = "White" });
        await _sut.UpdateAsync(product.Id, Outdoor(price: 950m) with { PricePrepared = 920m });
        await _sut.UpdateAsync(product.Id, Outdoor(price: 950m));
        await _sut.CreateAsync(Outdoor(model: "RXF50", price: 1200m)); // another product's prices stay its own

        var prices = await _sut.GetPricesAsync(product.Id);

        Assert.Equal([(950m, null), (950m, 920m), (900m, (decimal?)null)], prices.Select(p => (p.Price, p.PricePrepared)));
        Assert.Equal(prices.Select(p => p.ValidFrom).OrderDescending(), prices.Select(p => p.ValidFrom));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetPricesAsync(404));
    }

    [Fact]
    public async Task A_price_changed_outside_the_screen_is_dated_too()
    {
        // As an import or a seed does: the products themselves, through the context.
        _db.Products.Add(new Product { PriceList = _retail, Brand = "Acme", Model = "A1", Price = 100m });
        await _db.SaveChangesAsync();
        var product = await _db.Products.SingleAsync();
        product.ExtraPrice = 15m;
        await _db.SaveChangesAsync();

        Assert.Equal([15m, 0m], (await _sut.GetPricesAsync(product.Id)).Select(p => p.ExtraPrice));
    }

    [Fact]
    public async Task What_the_catalogue_could_not_sell_is_refused()
    {
        foreach (var bad in new[]
                 {
                     Outdoor() with { Brand = " " },
                     Outdoor() with { Model = new string('x', 101) },
                     Outdoor() with { Category = "Heater" },
                     Outdoor() with { PriceListId = 404 },
                     Outdoor() with { Price = -1m },
                     Outdoor() with { PricePrepared = 10.001m },
                     Outdoor() with { HydronicPrice = -1m },
                     Outdoor() with { Stock = -1 },
                     Outdoor() with { Ean = "12345678901234" },
                     Outdoor() with { RefrigerantGas = new string('R', 21) },
                 })
        {
            await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateAsync(bad));
        }
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.UpdateAsync(404, Outdoor()));
        Assert.Empty(_db.Products);
    }

    [Fact]
    public async Task A_price_list_has_a_brand_and_model_once()
    {
        var first = await _sut.CreateAsync(Outdoor());
        var second = await _sut.CreateAsync(Outdoor(model: "RXF50"));

        await Assert.ThrowsAsync<ConflictException>(() => _sut.CreateAsync(Outdoor("daikin", "rxf35")));
        await Assert.ThrowsAsync<ConflictException>(() => _sut.UpdateAsync(second.Id, Outdoor()));

        // Saving it again, or selling it on another list too, is fine.
        await _sut.UpdateAsync(first.Id, Outdoor(price: 800m));
        await _sut.CreateAsync(Outdoor() with { PriceListId = _promo.Id });
    }

    [Fact]
    public async Task The_list_is_ordered_by_brand_and_model_searched_by_word_and_filtered()
    {
        await _sut.CreateAsync(Outdoor("Mitsubishi", "MUZ-35", 700m));
        await _sut.CreateAsync(Outdoor("Daikin", "RXF50", 1200m) with { Active = false });
        await _sut.CreateAsync(Outdoor("Daikin", "RXF35", 900m) with { Ean = "4548848000000" });
        await _sut.CreateAsync(Outdoor("Daikin", "FTXF35", 500m) with { Category = ProductCategories.Indoor, PriceListId = _promo.Id });

        async Task<IEnumerable<string>> Models(ProductListQuery query) => (await _sut.ListAsync(query)).Items.Select(p => p.Model);

        Assert.Equal(["FTXF35", "RXF35", "RXF50", "MUZ-35"], await Models(new()));
        Assert.Equal(["RXF50", "RXF35", "MUZ-35", "FTXF35"], await Models(new() { Sort = "price:desc" }));
        Assert.Equal(["FTXF35", "RXF35"], await Models(new() { Search = " 35 DAIKIN " }));
        Assert.Equal(["RXF35"], await Models(new() { Search = "4548848" }));
        Assert.Equal(["RXF50"], await Models(new() { Active = false }));
        Assert.Equal(["FTXF35"], await Models(new() { Category = "indoor" }));
        Assert.Equal(["FTXF35"], await Models(new() { PriceListId = _promo.Id }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ListAsync(new() { Category = "Heater" }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ListAsync(new() { Sort = "ean" }));
    }

    [Fact]
    public async Task A_product_on_a_quote_is_retired_not_deleted()
    {
        var product = await _sut.CreateAsync(Outdoor());
        var quote = new Quote { Client = TestDb.AddClient(_db), Number = 1 };
        quote.Products.Add(new QuoteProduct { ProductId = product.Id, Role = Domain.Enums.ProductRole.ExternalUnit, Quantity = 1, Price = 900m });
        _db.Quotes.Add(quote);
        await _db.SaveChangesAsync();

        var error = await Assert.ThrowsAsync<ConflictException>(() => _sut.DeleteAsync(product.Id));
        Assert.Contains("Daikin RXF35", error.Message);

        await _sut.UpdateAsync(product.Id, Outdoor(price: 1000m) with { Active = false });
        var lookups = new LookupService(_db);
        Assert.Empty(await lookups.GetProductsAsync(new ProductLookupQuery()));
        // The quote still finds it, and keeps the price it was made at.
        Assert.False(Assert.Single(await lookups.GetProductsAsync(new ProductLookupQuery { Ids = [product.Id] })).Active);
        Assert.Equal(900m, (await _db.QuoteProducts.SingleAsync()).Price);
    }

    [Fact]
    public async Task A_photo_is_a_private_file_replaced_and_removed_with_its_product()
    {
        var product = await _sut.CreateAsync(Outdoor());
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.GetPhotoUrlAsync(product.Id));

        Assert.True((await _sut.SetPhotoAsync(product.Id, new MemoryStream(Jpeg))).HasPhoto);
        var (first, file) = Assert.Single(_storage.Documents);
        Assert.StartsWith($"products/{product.Id}/", first);
        Assert.EndsWith(".jpg", first);
        Assert.Equal("image/jpeg", file.ContentType);
        Assert.Equal(FakeStorage.SignedUrl(first, DocumentLinks.Lifetime), await _sut.GetPhotoUrlAsync(product.Id));

        await _sut.SetPhotoAsync(product.Id, new MemoryStream(Png));
        var second = Assert.Single(_storage.Documents).Key; // the first is gone
        Assert.EndsWith(".png", second);

        // Editing the fields leaves the photo alone.
        Assert.True((await _sut.UpdateAsync(product.Id, Outdoor(price: 1m))).HasPhoto);

        Assert.False((await _sut.RemovePhotoAsync(product.Id)).HasPhoto);
        Assert.Empty(_storage.Documents);
        Assert.False((await _sut.RemovePhotoAsync(product.Id)).HasPhoto);

        await _sut.SetPhotoAsync(product.Id, new MemoryStream(Jpeg));
        await _sut.DeleteAsync(product.Id);
        Assert.Empty(_storage.Documents);
        Assert.Empty(_db.Products);
    }

    [Fact]
    public async Task Only_an_image_a_browser_shows_is_taken_as_a_photo()
    {
        var product = await _sut.CreateAsync(Outdoor());

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.SetPhotoAsync(product.Id, new MemoryStream("%PDF-1.7 not a photo"u8.ToArray())));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.SetPhotoAsync(product.Id, new MemoryStream("<svg onload=x>"u8.ToArray())));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.SetPhotoAsync(product.Id, new MemoryStream([])));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.SetPhotoAsync(product.Id, new MemoryStream([.. Jpeg, .. new byte[ProductAdminService.MaxPhotoBytes]])));

        Assert.Empty(_storage.Documents);
    }
}
