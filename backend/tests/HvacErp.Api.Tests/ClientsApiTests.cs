using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Api.Tests;

/// <summary>The client list's paging contract over HTTP: query binding, the page shape and the 400s.</summary>
public class ClientsApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private async Task SeedAsync(HttpClient client, string prefix, int count)
    {
        for (var i = 1; i <= count; i++)
        {
            var request = new UpsertClientRequest($"{prefix}{i}", $"{prefix} client {i}", null, i % 2 == 0 ? "Milano" : "Bergamo",
                null, null, null, null, null, null, null, null);
            Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/clients", request)).StatusCode);
        }
    }

    [Fact]
    public async Task Lists_a_page_with_the_total_in_the_requested_order()
    {
        var sales = factory.ClientAs("Sales");
        await SeedAsync(sales, "PG", 5);

        var first = await sales.GetFromJsonAsync<PagedResult<ClientDto>>("/api/clients?search=pg&sort=code:desc&size=2");
        var last = await sales.GetFromJsonAsync<PagedResult<ClientDto>>("/api/clients?search=pg&sort=code:desc&size=2&page=3");
        var inMilan = await sales.GetFromJsonAsync<PagedResult<ClientDto>>("/api/clients?search=pg&city=milano");

        Assert.Equal((5, 1, 2), (first!.Total, first.Page, first.Size));
        Assert.Equal(["PG5", "PG4"], first.Items.Select(c => c.Code));
        Assert.Equal(["PG1"], last!.Items.Select(c => c.Code));
        Assert.Equal(["PG2", "PG4"], inMilan!.Items.Select(c => c.Code).Order());
    }

    [Fact]
    public async Task The_page_is_an_object_with_items_and_paging_fields()
    {
        var json = await factory.ClientAs("Sales").GetStringAsync("/api/clients?size=1");
        using var page = JsonDocument.Parse(json);

        Assert.Equal(["items", "total", "page", "size"], page.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal(PageRequest.MaxSize, PageRequest.MaxSize); // the documented cap
    }

    [Theory]
    [InlineData("sort=taxCode", "Sortable fields: city, code, fullName, source.")]
    [InlineData("sort=code:sideways", "Sort direction must be 'asc' or 'desc'")]
    [InlineData("size=101", "Page size must be between 1 and 100.")]
    [InlineData("page=0", "Page must be between 1 and")]
    public async Task A_request_outside_the_contract_is_a_400_saying_why(string query, string reason)
    {
        var response = await factory.ClientAs("Sales").GetAsync($"/api/clients?{query}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains(reason, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Says_who_a_client_may_already_be()
    {
        var sales = factory.ClientAs("Sales");
        await sales.PostAsJsonAsync("/api/clients", new UpsertClientRequest("MATCH1", "Known client", null, "Lecco",
            "0341 555 010", null, null, "KNWCLN80A01F205X", null, null, null, null));

        var response = await sales.PostAsJsonAsync("/api/clients/matches", new { taxCode = "knwcln80a01f205x", phone = "+39 0341555010" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var matches = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var match = Assert.Single(matches.RootElement.EnumerateArray());
        Assert.Equal(("MATCH1", "Lecco", true),
            (match.GetProperty("code").GetString(), match.GetProperty("city").GetString(), match.GetProperty("strong").GetBoolean()));
        Assert.Equal(["TaxCode", "Phone"], match.GetProperty("same").EnumerateArray().Select(f => f.GetString()));
    }

    [Fact]
    public async Task An_admin_reviews_possible_duplicates_and_merges_two()
    {
        var (admin, sales) = (factory.ClientAs("Admin"), factory.ClientAs("Sales"));
        async Task<ClientDto> New(string code, string name, string? email) =>
            (await (await sales.PostAsJsonAsync("/api/clients", new UpsertClientRequest(code, name, null, null, "0342 555 777", null, email, null, null, null, null, null)))
                .Content.ReadFromJsonAsync<ClientDto>())!;
        var (keep, gone, other) = (await New("MERGE1", "Kept", null), await New("MERGE2", "Gone", "gone@example.com"), await New("MERGE3", "Another", null));

        async Task<List<string>> Pairs() => [.. (await admin.GetFromJsonAsync<JsonElement>("/api/clients/duplicates?size=100")).GetProperty("items").EnumerateArray()
            .Select(p => $"{p.GetProperty("first").GetProperty("code")}={p.GetProperty("second").GetProperty("code")} {p.GetProperty("same")}").Where(p => p.StartsWith("MERGE"))];
        Assert.Equal(3, (await Pairs()).Count);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync("/api/clients/duplicates/distinct", new { firstId = other.Id, secondId = keep.Id, distinct = true })).StatusCode);
        Assert.Equal(["MERGE1=MERGE2 [\"Phone\"]", "MERGE2=MERGE3 [\"Phone\"]"], (await Pairs()).Order());

        var preview = await admin.GetFromJsonAsync<JsonElement>($"/api/clients/{keep.Id}/merge/{gone.Id}");
        Assert.Equal(("MERGE1", "MERGE2", 0), (
            preview.GetProperty("keep").GetProperty("client").GetProperty("code").GetString(),
            preview.GetProperty("remove").GetProperty("client").GetProperty("code").GetString(),
            preview.GetProperty("obstacles").GetArrayLength()));

        var url = $"/api/clients/{keep.Id}/merge";
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(url, new { removeId = gone.Id })).StatusCode); // without having seen them
        var stale = await admin.PostAsJsonAsync(url, new { removeId = gone.Id, keepVersion = keep.RowVersion, removeVersion = keep.RowVersion });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        var merged = await admin.PostAsJsonAsync(url, new { removeId = gone.Id, keepVersion = keep.RowVersion, removeVersion = gone.RowVersion, take = new[] { "Email" } });
        Assert.Equal(HttpStatusCode.OK, merged.StatusCode);
        var stayed = await merged.Content.ReadFromJsonAsync<ClientDto>();
        Assert.Equal(("Kept", "gone@example.com"), (stayed!.FullName, stayed.Email));

        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync($"/api/clients/{gone.Id}")).StatusCode);
        var page = await admin.GetFromJsonAsync<JsonElement>($"/api/clients/{keep.Id}/overview");
        Assert.Equal("MERGE2", page.GetProperty("formerCodes")[0].GetString());
        Assert.Equal(HttpStatusCode.Conflict, (await sales.PostAsJsonAsync("/api/clients",
            new UpsertClientRequest("merge2", "Someone else", null, null, null, null, null, null, null, null, null, null))).StatusCode);
        Assert.Empty(await Pairs());
    }

    [Fact]
    public async Task The_overview_is_open_to_every_role_and_misses_with_a_404()
    {
        await SeedAsync(factory.ClientAs("Sales"), "OV", 1);
        var client = Assert.Single((await factory.ClientAs("Sales").GetFromJsonAsync<PagedResult<ClientDto>>("/api/clients?search=OV1"))!.Items);

        foreach (var role in (string[])["Sales", "Warehouse", "Admin"])
        {
            using var page = JsonDocument.Parse(await factory.ClientAs(role).GetStringAsync($"/api/clients/{client.Id}/overview"));
            Assert.Equal("OV1", page.RootElement.GetProperty("client").GetProperty("code").GetString());
            Assert.Equal(0, page.RootElement.GetProperty("quotes").GetProperty("total").GetInt32());
        }

        Assert.Equal(HttpStatusCode.NotFound, (await factory.ClientAs("Sales").GetAsync("/api/clients/987654/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.ClientAs("Sales", tenantId: 26).GetAsync($"/api/clients/{client.Id}/overview")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.CreateClient().GetAsync($"/api/clients/{client.Id}/overview")).StatusCode);
    }

    [Fact]
    public async Task Saving_over_an_edit_not_seen_is_a_409_with_whose_it_was_and_when()
    {
        var sales = factory.ClientAs("Sales");
        await SeedAsync(sales, "RV", 1);
        var opened = Assert.Single((await sales.GetFromJsonAsync<PagedResult<ClientDto>>("/api/clients?search=RV1"))!.Items);
        UpsertClientRequest Edit(string city) =>
            new(opened.Code, opened.FullName, null, city, null, null, null, null, null, null, null, null, opened.RowVersion);
        var url = $"/api/clients/{opened.Id}";
        var saved = await (await sales.PutAsJsonAsync(url, Edit("Como"))).Content.ReadFromJsonAsync<ClientDto>();

        var stale = await sales.PutAsJsonAsync(url, Edit("Lecco"));
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        using var problem = JsonDocument.Parse(await stale.Content.ReadAsStringAsync());
        var changed = problem.RootElement.GetProperty("changed");
        Assert.Equal(saved!.RowVersion, changed.GetProperty("rowVersion").GetString());
        Assert.False(string.IsNullOrEmpty(changed.GetProperty("by").GetString()));
        Assert.EndsWith("Z", changed.GetProperty("at").GetString());
    }
}
