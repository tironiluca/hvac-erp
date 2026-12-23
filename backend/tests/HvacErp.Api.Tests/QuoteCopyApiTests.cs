using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Api.Tests;

/// <summary>
/// Quote revisions, versions and duplicates over HTTP: 201 with the new quote's address, always in the
/// original's store, and the series. Seeded in a company of its own with two stores.
/// </summary>
public class QuoteCopyApiTests : IClassFixture<ApiFactory>
{
    private const int TenantId = 81;
    private const int StoreId = 91;
    private const int BranchId = 92;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly ApiFactory _factory;
    private readonly int _quoteId;
    private readonly int _otherClientId;

    public QuoteCopyApiTests(ApiFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        using var system = db.AsSystem();
        if (!db.Tenants.Any(t => t.Id == TenantId))
        {
            db.Tenants.Add(new Tenant { Id = TenantId, Name = "Copies" });
            db.Stores.AddRange(
                new Store { Id = StoreId, TenantId = TenantId, Name = "Main" },
                new Store { Id = BranchId, TenantId = TenantId, Name = "Branch" });
            if (!db.VatOptions.Any(v => v.Code == VatCodes.Exempt))
            {
                db.VatOptions.Add(new VatOption { Code = VatCodes.Exempt, Label = "Exempt", BlendShape = VatBlendShapes.None, MachinesMultiplier = 1m, InstallationMultiplier = 1m });
            }
            if (!db.QuoteDepartments.Any(d => d.Code == QuoteDepartmentCodes.Store))
            {
                db.QuoteDepartments.Add(new QuoteDepartment { Code = QuoteDepartmentCodes.Store, Label = "Store" });
            }
            var client = new Client { TenantId = TenantId, Code = "C1", FullName = "Copied Srl" };
            db.Clients.AddRange(client, new Client { TenantId = TenantId, Code = "C2", FullName = "Second Srl" });
            // In the branch, whose series starts at 40; nothing to price, so the catalogue stays out of it.
            db.Quotes.Add(new Quote
            {
                TenantId = TenantId, StoreId = BranchId, Client = client, Number = 40, Version = 1,
                Vat = VatCodes.Exempt, CurrentStatus = QuoteStatusCodes.Confirmed, InstallationCity = "Lecco",
            });
            db.SaveChanges();
        }

        _quoteId = db.Quotes.Single(q => q.TenantId == TenantId && q.Number == 40 && q.Version == 1 && q.Revision == 0).Id;
        _otherClientId = db.Clients.Single(c => c.TenantId == TenantId && c.Code == "C2").Id;
    }

    /// <summary>A salesperson of both stores with neither selected.</summary>
    private HttpClient Sales() => _factory.ClientAs("Sales", TenantId, $"{StoreId},{BranchId}");

    [Fact]
    public async Task Copies_are_created_in_the_originals_store_and_listed_in_its_series()
    {
        var revision = await CopyAsync("revisions");
        var version = await CopyAsync("versions");
        var duplicate = await CopyAsync("duplicates", new { clientId = _otherClientId });

        Assert.Equal((40, 1, 1, "Lecco"), (revision.Number, revision.Version, revision.Revision, revision.InstallationCity));
        Assert.Equal((40, 2, 0), (version.Number, version.Version, version.Revision));
        Assert.Equal((41, 1, 0, _otherClientId), (duplicate.Number, duplicate.Version, duplicate.Revision, duplicate.ClientId));
        Assert.Null(duplicate.InstallationCity);

        var series = await Sales().GetFromJsonAsync<List<QuoteListItemDto>>($"/api/quotes/{version.Id}/series", Json);
        Assert.Equal([_quoteId, revision.Id, version.Id], series!.Select(q => q.Id));
        Assert.All(series!, q => Assert.Equal(BranchId, q.StoreId));
        var branch = await Sales().GetFromJsonAsync<JsonElement>($"/api/quotes?storeId={BranchId}");
        Assert.Contains(duplicate.Id, branch.GetProperty("items").EnumerateArray().Select(q => q.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task A_quote_of_another_store_is_not_found_and_an_unknown_client_neither()
    {
        var mainOnly = _factory.ClientAs("Sales", TenantId, StoreId.ToString());

        Assert.Equal(HttpStatusCode.NotFound, (await mainOnly.GetAsync($"/api/quotes/{_quoteId}/series")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await mainOnly.PostAsync($"/api/quotes/{_quoteId}/revisions", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await Sales().PostAsJsonAsync($"/api/quotes/{_quoteId}/duplicates", new { clientId = 987654 })).StatusCode);
    }

    private async Task<QuoteDetailDto> CopyAsync(string kind, object? body = null)
    {
        var response = await Sales().PostAsJsonAsync($"/api/quotes/{_quoteId}/{kind}", body ?? new { });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var copy = (await response.Content.ReadFromJsonAsync<QuoteDetailDto>(Json))!;
        Assert.EndsWith($"/api/quotes/{copy.Id}", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
        return copy;
    }

    [Fact]
    public async Task A_quote_is_confirmed_with_the_version_seen_or_as_the_previous_release_did_without_a_body()
    {
        var sales = Sales();

        var stale = await sales.PostAsJsonAsync($"/api/quotes/{_quoteId}/confirm", new ConfirmQuoteRequest(Guid.NewGuid().ToString()));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.Contains("\"changed\"", await stale.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NotFound, (await sales.PostAsync("/api/quotes/987654/confirm", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sales.PostAsJsonAsync("/api/quotes/987654/confirm", new { })).StatusCode);
    }
}
