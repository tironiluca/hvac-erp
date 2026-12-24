using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace HvacErp.Api.Tests;

/// <summary>
/// The company's catalogue (products, product types, service items, extra types, incentive schemes, price lists) through the real
/// HTTP pipeline: the Admin's alone, paged, and kept from deleting what a record names.
/// </summary>
public class CatalogueApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(JsonSerializerOptions.Web))!;
    }

    [Fact]
    public async Task An_admin_keeps_price_lists_with_their_discount_ladder()
    {
        var admin = factory.ClientAs("Admin", tenantId: 51);

        var retail = await ReadAsync<PriceListAdminDto>(await admin.PostAsJsonAsync("/api/admin/price-lists",
            new UpsertPriceListRequest("Retail", 22m, 30m, 0m, 50m, 15m, 100m, false, [10m, 5m])));
        Assert.Equal([10m, 5m], retail.DiscountTiers);

        var edited = await ReadAsync<PriceListAdminDto>(await admin.PutAsJsonAsync($"/api/admin/price-lists/{retail.Id}",
            new UpsertPriceListRequest("Retail", 22m, 35m, 0m, 50m, 15m, 100m, true, [8m])));
        Assert.Equal((35m, true), (edited.Markup, edited.CoversExternalCode));
        Assert.Equal([8m], edited.DiscountTiers);

        var page = await admin.GetFromJsonAsync<PagedResult<PriceListAdminDto>>("/api/admin/price-lists?search=ret", JsonSerializerOptions.Web);
        Assert.Equal([8m], Assert.Single(page!.Items).DiscountTiers);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/price-lists",
            new UpsertPriceListRequest("Bad", 22m, 30m, 0m, 0m, 0m, 0m, false, [150m]))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/admin/price-lists",
            new UpsertPriceListRequest("retail", 22m, 30m, 0m, 0m, 0m, 0m, false, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/admin/price-lists?sort=vat")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/price-lists/{retail.Id}")).StatusCode);
    }

    [Fact]
    public async Task An_admin_keeps_products_and_the_wizard_is_offered_the_active_ones()
    {
        var admin = factory.ClientAs("Admin", tenantId: 55);
        var retail = await ReadAsync<PriceListAdminDto>(await admin.PostAsJsonAsync("/api/admin/price-lists",
            new UpsertPriceListRequest("Retail", 22m, 0m, 0m, 0m, 0m, 0m, false, null)));
        var request = new UpsertProductRequest(retail.Id, "Daikin", "RXF35", ProductCategories.Outdoor, 900m, RefrigerantGas: "R32");

        var added = await ReadAsync<ProductAdminDto>(await admin.PostAsJsonAsync("/api/admin/products", request));
        Assert.Equal(("Retail", "R32", false, true), (added.PriceList, added.RefrigerantGas, added.HasPhoto, added.Active));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/admin/products", request)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/products", request with { Model = "X", Category = "Heater" })).StatusCode);

        var url = $"/api/admin/products/{added.Id}";
        var page = await admin.GetFromJsonAsync<PagedResult<ProductAdminDto>>(
            $"/api/admin/products?search=rxf&category=Outdoor&active=true&priceListId={retail.Id}", JsonSerializerOptions.Web);
        Assert.Equal(added, Assert.Single(page!.Items));
        Assert.Single((await admin.GetFromJsonAsync<List<ProductDto>>("/api/lookups/products?category=Outdoor", JsonSerializerOptions.Web))!);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/admin/price-lists/{retail.Id}")).StatusCode);

        await ReadAsync<ProductAdminDto>(await admin.PutAsJsonAsync(url, request with { Active = false, Price = 950m }));
        var prices = await admin.GetFromJsonAsync<List<ProductPriceDto>>($"{url}/prices", JsonSerializerOptions.Web);
        Assert.Equal([950m, 900m], prices!.Select(p => p.Price));
        Assert.All(prices!, p => Assert.False(string.IsNullOrEmpty(p.ChangedBy)));
        Assert.Equal(HttpStatusCode.NotFound, (await factory.ClientAs("Admin", tenantId: 56).GetAsync($"{url}/prices")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientAs("Sales", tenantId: 55).GetAsync($"{url}/prices")).StatusCode);
        Assert.Empty((await admin.GetFromJsonAsync<List<ProductDto>>("/api/lookups/products?category=Outdoor", JsonSerializerOptions.Web))!);

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"{url}/photo/url")).StatusCode);
        using var notAPhoto = new MultipartFormDataContent { { new ByteArrayContent("<html>"u8.ToArray()), "file", "photo.jpg" } };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsync($"{url}/photo", notAPhoto)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await factory.ClientAs("Admin", tenantId: 56).DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(url)).StatusCode);
    }

    [Fact]
    public async Task A_service_item_on_a_quote_is_retired_not_deleted_and_the_lookup_flags_it()
    {
        const int tenantId = 52, storeId = 152;
        var admin = factory.ClientAs("Admin", tenantId, storeId.ToString());
        var type = await ReadAsync<ProductTypeAdminDto>(await admin.PostAsJsonAsync("/api/admin/product-types",
            new UpsertProductTypeRequest("Split", null)));
        var bracket = await ReadAsync<ServiceItemDto>(await admin.PostAsJsonAsync("/api/admin/service-items",
            new UpsertServiceItemRequest("Bracket", null, 25m, type.Id)));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            db.Stores.Add(new Store { Id = storeId, TenantId = tenantId, Name = "Main" });
            var quote = new Quote
            {
                TenantId = tenantId, StoreId = storeId, Number = 1,
                Client = new Client { TenantId = tenantId, Code = "CT1", FullName = "Mario Rossi" },
            };
            quote.ServiceItems.Add(new QuoteServiceItem { TenantId = tenantId, ServiceItemId = bracket.Id, UnitPrice = 25m });
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/admin/service-items/{bracket.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.DeleteAsync($"/api/admin/product-types/{type.Id}")).StatusCode);
        await ReadAsync<ServiceItemDto>(await admin.PutAsJsonAsync($"/api/admin/service-items/{bracket.Id}",
            new UpsertServiceItemRequest("Bracket", null, 25m, type.Id, Active: false)));

        var retired = await admin.GetFromJsonAsync<PagedResult<ServiceItemDto>>("/api/admin/service-items?active=false", JsonSerializerOptions.Web);
        Assert.Equal(["Bracket"], retired!.Items.Select(s => s.Name));
        var lookup = await admin.GetFromJsonAsync<List<ServiceItemDto>>("/api/lookups/service-items", JsonSerializerOptions.Web);
        Assert.False(Assert.Single(lookup!).Active);
    }

    [Fact]
    public async Task An_extra_type_keeps_its_code_and_is_listed_by_position()
    {
        var admin = factory.ClientAs("Admin", tenantId: 53);
        var wiring = await ReadAsync<ExtraTypeDto>(await admin.PostAsJsonAsync("/api/admin/extra-types",
            new UpsertExtraTypeRequest("wiring", "Wiring", null, 12m, true, false, 2)));
        await ReadAsync<ExtraTypeDto>(await admin.PostAsJsonAsync("/api/admin/extra-types",
            new UpsertExtraTypeRequest("SCAFFOLD", "Scaffolding", null, 200m, false, false, 1)));
        Assert.Equal("WIRING", wiring.Code);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/admin/extra-types/{wiring.Id}",
            new UpsertExtraTypeRequest("CABLE", "Wiring", null, 12m, true, false, 2))).StatusCode);

        var page = await admin.GetFromJsonAsync<PagedResult<ExtraTypeDto>>("/api/admin/extra-types", JsonSerializerOptions.Web);
        Assert.Equal(["SCAFFOLD", "WIRING"], page!.Items.Select(e => e.Code));
    }

    [Fact]
    public async Task An_admin_sets_how_long_the_work_takes_and_whoever_reads_a_quote_gets_its_estimate()
    {
        const int tenantId = 57, storeId = 157;
        var admin = factory.ClientAs("Admin", tenantId, storeId.ToString());
        var times = new InstallationTimesDto(2, 3, null, 1, 8);
        int quoteId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            db.Stores.Add(new Store { Id = storeId, TenantId = tenantId, Name = "Main" });
            var quote = new Quote
            {
                TenantId = tenantId, StoreId = storeId, Number = 1,
                Client = new Client { TenantId = tenantId, Code = "CT1", FullName = "Mario Rossi" },
            };
            quote.Products.Add(new QuoteProduct
            {
                TenantId = tenantId, Role = ProductRole.InternalUnit, Quantity = 2,
                Product = new Product
                {
                    TenantId = tenantId, Brand = "Acme", Model = "A1",
                    PriceList = new ProductPriceList { TenantId = tenantId, Description = "Retail" },
                },
            });
            db.Quotes.Add(quote);
            await db.SaveChangesAsync();
            quoteId = quote.Id;
        }

        var url = $"/api/quotes/{quoteId}/installation-estimate";
        Assert.Equal(new InstallationEstimateDto(null, null), await admin.GetFromJsonAsync<InstallationEstimateDto>(url, JsonSerializerOptions.Web));
        Assert.Equal(times, await ReadAsync<InstallationTimesDto>(await admin.PutAsJsonAsync("/api/admin/installation-times", times)));
        Assert.Equal(times, await admin.GetFromJsonAsync<InstallationTimesDto>("/api/admin/installation-times", JsonSerializerOptions.Web));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync("/api/admin/installation-times", times with { HoursPerDay = 0 })).StatusCode);

        var warehouse = factory.ClientAs("Warehouse", tenantId, storeId.ToString());
        Assert.Equal(new InstallationEstimateDto(6, 2), await warehouse.GetFromJsonAsync<InstallationEstimateDto>(url, JsonSerializerOptions.Web));
        Assert.Equal(HttpStatusCode.NotFound, (await factory.ClientAs("Admin", tenantId: 58).GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task An_admin_sets_from_when_on_something_needs_attention()
    {
        const string url = "/api/admin/attention-limits";
        var admin = factory.ClientAs("Admin", tenantId: 60);
        var usual = new AttentionLimitsDto(30, 180, 60, 24);
        Assert.Equal(usual, await admin.GetFromJsonAsync<AttentionLimitsDto>(url, JsonSerializerOptions.Web));

        var own = new AttentionLimitsDto(14, 90, 10, 48);
        Assert.Equal(own, await ReadAsync<AttentionLimitsDto>(await admin.PutAsJsonAsync(url, own)));
        Assert.Equal(own, await admin.GetFromJsonAsync<AttentionLimitsDto>(url, JsonSerializerOptions.Web));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, own with { QuoteDays = 14 })).StatusCode);

        var counts = await admin.GetFromJsonAsync<List<AttentionDto>>("/api/dashboard/attention?today=2026-12-24", JsonSerializerOptions.Web);
        Assert.Equal(14, counts!.Single(a => a.Kind == "IdleQuotes").Limit);
        Assert.Equal(usual, await factory.ClientAs("Admin", tenantId: 61).GetFromJsonAsync<AttentionLimitsDto>(url, JsonSerializerOptions.Web));
    }

    [Fact]
    public async Task An_admin_enters_which_units_go_together_and_the_wizard_reads_it()
    {
        var admin = factory.ClientAs("Admin", tenantId: 59);
        int outdoor, indoor;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            var list = new ProductPriceList { TenantId = 59, Description = "Retail" };
            var products = new[] { ProductCategories.Outdoor, ProductCategories.Indoor }
                .Select(c => new Product { TenantId = 59, Brand = "Acme", Model = c, Category = c, PriceList = list }).ToArray();
            db.Products.AddRange(products);
            await db.SaveChangesAsync();
            (outdoor, indoor) = (products[0].Id, products[1].Id);
        }

        var (url, lookup) = ($"/api/admin/unit-matrices/{outdoor}", $"/api/lookups/products/{outdoor}/matrix");
        var request = new UpdateUnitMatrixRequest(2, "Data book", [new(indoor, "25")], [new("25+25", 5, 6)]);
        var saved = await ReadAsync<UnitMatrixDto>(await admin.PutAsJsonAsync(url, request));
        Assert.Equal(new MatrixIndoorUnitDto(indoor, "Acme", "Indoor", true, "25"), Assert.Single(saved.IndoorUnits));
        Assert.Equal(outdoor, Assert.Single((await admin.GetFromJsonAsync<List<UnitMatrixListItemDto>>("/api/admin/unit-matrices", JsonSerializerOptions.Web))!).ProductId);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, request with { IndoorUnits = [] })).StatusCode);

        var sales = factory.ClientAs("Sales", tenantId: 59);
        Assert.Equal(new MatrixCombinationDto("25+25", 5, 6), Assert.Single((await sales.GetFromJsonAsync<UnitMatrixDto>(lookup, JsonSerializerOptions.Web))!.Combinations));
        // Another company neither reads nor changes it.
        var stranger = factory.ClientAs("Admin", tenantId: 60);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync(lookup)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PutAsJsonAsync(url, request)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.DeleteAsync(url)).StatusCode);

        async Task<HttpResponseMessage> Import(HttpClient client, string csv, bool apply)
        {
            using var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "file", "units.csv" } };
            return await client.PostAsync($"/api/admin/unit-matrices/import?apply={apply}", form);
        }
        const string csv = "outdoor;combination;cooling_kw\nOutdoor;25+25;5,5";
        var dry = await ReadAsync<UnitMatrixImportDto>(await Import(admin, csv, apply: false));
        Assert.Equal((false, new ImportCountsDto(0, 1, 0)), (dry.Applied, Assert.Single(dry.OutdoorUnits).Combinations));
        Assert.True((await ReadAsync<UnitMatrixImportDto>(await Import(admin, csv, apply: true))).Applied);
        Assert.Equal(new MatrixCombinationDto("25+25", 5.5m, null), Assert.Single((await sales.GetFromJsonAsync<UnitMatrixDto>(lookup, JsonSerializerOptions.Web))!.Combinations));
        Assert.Equal("Outdoor is not in the catalogue.", Assert.Single((await ReadAsync<UnitMatrixImportDto>(await Import(stranger, csv, apply: true))).Problems).Message);
        Assert.Equal(HttpStatusCode.BadRequest, (await Import(admin, "no;columns", apply: true)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(url)).StatusCode);
        Assert.Empty((await sales.GetFromJsonAsync<UnitMatrixDto>(lookup, JsonSerializerOptions.Web))!.IndoorUnits);
    }

    [Fact]
    public async Task An_admin_keeps_incentive_schemes_and_the_lookup_flags_the_retired_ones()
    {
        var admin = factory.ClientAs("Admin", tenantId: 55);
        var warranty = await ReadAsync<IncentiveSchemeAdminDto>(await admin.PostAsJsonAsync("/api/admin/incentive-schemes",
            new { code = "warranty", label = "Warranty", kind = "QuoteAmount", sortOrder = 2, percent = 8, addToPrice = true, chargeBeforeVat = true }));
        Assert.Equal(("WARRANTY", 8m, true, true, true, 0),
            (warranty.Code, warranty.Percent, warranty.AddToPrice, warranty.ChargeBeforeVat, warranty.Active, warranty.Quotes));

        var discount = new UpsertIncentiveSchemeRequest("DISCOUNT_50", "Invoice discount", IncentiveKinds.InvoiceDiscount, 1, Percent: 50m,
            Threshold: 2000m, RateBelowThreshold: 1.3m, RateAboveThreshold: 1.2m, RoundingStep: 50m);
        await ReadAsync<IncentiveSchemeAdminDto>(await admin.PostAsJsonAsync("/api/admin/incentive-schemes", discount));
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/admin/incentive-schemes", discount)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/incentive-schemes",
            discount with { Code = "NO_STEP", Label = "No step", RoundingStep = null })).StatusCode);

        var url = $"/api/admin/incentive-schemes/{warranty.Id}";
        var edit = new UpsertIncentiveSchemeRequest("WARRANTY", "Warranty", IncentiveKinds.QuoteAmount, 2, Percent: 9.5m, AddToPrice: true);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, edit with { Kind = IncentiveKinds.InvoiceDiscount })).StatusCode);
        var saved = await ReadAsync<IncentiveSchemeAdminDto>(await admin.PutAsJsonAsync(url, edit));
        Assert.Equal((9.5m, false), (saved.Percent, saved.ChargeBeforeVat));

        var page = await admin.GetFromJsonAsync<PagedResult<IncentiveSchemeAdminDto>>("/api/admin/incentive-schemes", JsonSerializerOptions.Web);
        Assert.Equal(["DISCOUNT_50", "WARRANTY"], page!.Items.Select(s => s.Code));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.GetAsync("/api/admin/incentive-schemes?sort=percent")).StatusCode);

        await ReadAsync<IncentiveSchemeAdminDto>(await admin.PutAsJsonAsync(url, edit with { Active = false }));
        var offered = await admin.GetFromJsonAsync<List<IncentiveSchemeDto>>("/api/lookups/incentive-schemes", JsonSerializerOptions.Web);
        Assert.Equal([("DISCOUNT_50", true), ("WARRANTY", false)], offered!.Select(s => (s.Code, s.Active)));
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync(url)).StatusCode);
    }

    [Theory]
    [InlineData("products")]
    [InlineData("product-types")]
    [InlineData("service-items")]
    [InlineData("extra-types")]
    [InlineData("incentive-schemes")]
    [InlineData("price-lists")]
    public async Task Only_an_admin_reads_or_changes_the_catalogue(string list)
    {
        var sales = factory.ClientAs("Sales", tenantId: 54);
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.GetAsync($"/api/admin/{list}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await sales.DeleteAsync($"/api/admin/{list}/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync($"/api/admin/{list}")).StatusCode);
    }
}
