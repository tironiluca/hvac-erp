using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;

namespace HvacErp.Api.Tests;

/// <summary>
/// The company's reference lists (installers, operators, client sources) through the real HTTP
/// pipeline: the Admin's, paged, and retired rather than deleted once a record names an entry.
/// </summary>
public class ReferenceListsApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<T>(JsonSerializerOptions.Web))!;
    }

    [Fact]
    public async Task An_admin_adds_edits_retires_and_lists_installers()
    {
        var admin = factory.ClientAs("Admin", tenantId: 41);

        var rossi = await ReadAsync<InstallerDto>(await admin.PostAsJsonAsync("/api/admin/installers",
            new UpsertInstallerRequest("Rossi", "333 1", "rossi@example.test", null, 1)));
        await ReadAsync<InstallerDto>(await admin.PostAsJsonAsync("/api/admin/installers",
            new UpsertInstallerRequest("Bianchi", null, null, null, 2)));

        var retired = await ReadAsync<InstallerDto>(await admin.PutAsJsonAsync($"/api/admin/installers/{rossi.Id}",
            new UpsertInstallerRequest("Rossi", "333 1", "rossi@example.test", null, 1, Active: false)));
        Assert.False(retired.Active);

        var active = await admin.GetFromJsonAsync<PagedResult<InstallerDto>>("/api/admin/installers?active=true", JsonSerializerOptions.Web);
        Assert.Equal(["Bianchi"], active!.Items.Select(i => i.Name));

        // The pickers still see the retired one, flagged, for the records that name them.
        var lookups = await admin.GetFromJsonAsync<List<InstallerDto>>("/api/lookups/installers", JsonSerializerOptions.Web);
        Assert.Equal([("Bianchi", true), ("Rossi", false)], lookups!.Select(i => (i.Name, i.Active)));

        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/admin/installers",
            new UpsertInstallerRequest("rossi", null, null, null, null))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync("/api/admin/installers",
            new UpsertInstallerRequest("Verdi", null, null, null, 0))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PostAsJsonAsync("/api/admin/installers",
            new UpsertInstallerRequest("Verdi", null, null, null, 1, StoreId: 404))).StatusCode);
        var ofAStore = await admin.GetFromJsonAsync<PagedResult<InstallerDto>>("/api/admin/installers?storeId=404&sort=store", JsonSerializerOptions.Web);
        Assert.Equal(2, ofAStore!.Total); // both work for every store
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/admin/installers/{rossi.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync($"/api/admin/installers/{rossi.Id}")).StatusCode);
    }

    [Fact]
    public async Task An_installers_calendar_is_read_without_signing_in_by_whoever_has_its_address()
    {
        // A feed is only served for a company that exists and is not suspended.
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            db.Tenants.Add(new Tenant { Id = 61, Name = "Feed Co" });
            await db.SaveChangesAsync();
        }
        var admin = factory.ClientAs("Admin", tenantId: 61);
        var anna = await ReadAsync<InstallerDto>(await admin.PostAsJsonAsync("/api/admin/installers", new UpsertInstallerRequest("Anna", null, null, null, 1)));
        Assert.Null(anna.CalendarFeedCreatedAt);

        var address = $"/api/admin/installers/{anna.Id}/calendar-feed";
        Assert.Equal(HttpStatusCode.NotFound, (await factory.ClientAs("Admin", tenantId: 62).PostAsync(address, null)).StatusCode);
        var feed = await ReadAsync<CalendarFeedKeyDto>(await admin.PostAsync(address, null));
        var listed = await admin.GetFromJsonAsync<PagedResult<InstallerDto>>("/api/admin/installers", JsonSerializerOptions.Web);
        Assert.Equal(feed.CreatedAt, Assert.Single(listed!.Items).CalendarFeedCreatedAt);

        var phone = factory.ClientAs(null);
        var response = await phone.GetAsync($"/api/calendar-feeds/{feed.Key}.ics?lang=it");
        Assert.Equal((HttpStatusCode.OK, "text/calendar", "utf-8"),
            (response.StatusCode, response.Content.Headers.ContentType!.MediaType, response.Content.Headers.ContentType.CharSet));
        Assert.True(response.Headers.CacheControl!.Private);
        Assert.Contains("X-WR-CALNAME:Feed Co · Anna", await response.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync(address)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await phone.GetAsync($"/api/calendar-feeds/{feed.Key}.ics")).StatusCode);
    }

    [Fact]
    public async Task Crew_moves_preserve_other_fields_and_require_an_admin_in_the_same_company()
    {
        var admin = factory.ClientAs("Admin", tenantId: 48);
        var installer = await ReadAsync<InstallerDto>(await admin.PostAsJsonAsync("/api/admin/installers",
            new UpsertInstallerRequest("Lee", "555 01", null, "North", null, Active: false)));
        var url = $"/api/admin/installers/{installer.Id}/crew";
        var move = new SetInstallerCrewRequest(99);

        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientAs("Operator", tenantId: 48).PutAsJsonAsync(url, move)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await factory.ClientAs("Admin", tenantId: 49).PutAsJsonAsync(url, move)).StatusCode);
        Assert.Equal(installer with { Crew = 99 }, await ReadAsync<InstallerDto>(await admin.PutAsJsonAsync(url, move)));
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, new SetInstallerCrewRequest(100))).StatusCode);
        var roster = await admin.GetFromJsonAsync<List<InstallerDto>>("/api/lookups/installers", JsonSerializerOptions.Web);
        Assert.Equal(installer with { Crew = 99 }, Assert.Single(roster!));
        Assert.Equal(installer, await ReadAsync<InstallerDto>(await admin.PutAsJsonAsync(url, new SetInstallerCrewRequest(null))));
    }

    [Fact]
    public async Task An_operator_named_on_a_quote_is_retired_not_deleted()
    {
        const int tenantId = 42, storeId = 142;
        var admin = factory.ClientAs("Admin", tenantId, storeId.ToString());
        var anna = await ReadAsync<OperatorDto>(await admin.PostAsJsonAsync("/api/admin/operators",
            new UpsertOperatorRequest("AN", "Anna", 21, null)));

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            db.Stores.Add(new Store { Id = storeId, TenantId = tenantId, Name = "Main" });
            db.Quotes.Add(new Quote
            {
                TenantId = tenantId, StoreId = storeId, Number = 1, OperatorId = anna.Id,
                Client = new Client { TenantId = tenantId, Code = "RL1", FullName = "Mario Rossi" },
            });
            db.SaveChanges();
        }

        var refused = await admin.DeleteAsync($"/api/admin/operators/{anna.Id}");
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Contains("inactive", await refused.Content.ReadAsStringAsync());

        var retired = await ReadAsync<OperatorDto>(await admin.PutAsJsonAsync($"/api/admin/operators/{anna.Id}",
            new UpsertOperatorRequest("AN", "Anna", 21, null, Active: false)));
        Assert.False(retired.Active);
    }

    [Fact]
    public async Task Client_sources_are_the_admins_own_company_only()
    {
        var admin = factory.ClientAs("Admin", tenantId: 43);
        await ReadAsync<ClientSourceDto>(await admin.PostAsJsonAsync("/api/admin/client-sources", new UpsertClientSourceRequest("Web")));

        var own = await admin.GetFromJsonAsync<PagedResult<ClientSourceDto>>("/api/admin/client-sources", JsonSerializerOptions.Web);
        Assert.Equal(["Web"], own!.Items.Select(s => s.Description));
        var other = await factory.ClientAs("Admin", tenantId: 44).GetFromJsonAsync<PagedResult<ClientSourceDto>>("/api/admin/client-sources", JsonSerializerOptions.Web);
        Assert.Empty(other!.Items);
    }

    [Fact]
    public async Task A_retired_source_stays_on_its_client_but_is_not_given_to_another()
    {
        var admin = factory.ClientAs("Admin", tenantId: 45);
        var fair = await ReadAsync<ClientSourceDto>(await admin.PostAsJsonAsync("/api/admin/client-sources", new UpsertClientSourceRequest("Trade fair")));
        var client = await ReadAsync<ClientDto>(await admin.PostAsJsonAsync("/api/clients",
            new UpsertClientRequest("RS1", "Mario Rossi", null, null, null, null, null, null, null, null, fair.Id, null)));
        await ReadAsync<ClientSourceDto>(await admin.PutAsJsonAsync($"/api/admin/client-sources/{fair.Id}", new UpsertClientSourceRequest("Trade fair", Active: false)));

        var kept = await admin.PutAsJsonAsync($"/api/clients/{client.Id}",
            new UpsertClientRequest("RS1", "Mario Rossi Jr", null, null, null, null, null, null, null, null, fair.Id, null));
        Assert.Equal(fair.Id, (await ReadAsync<ClientDto>(kept)).SourceId);

        var refused = await admin.PostAsJsonAsync("/api/clients",
            new UpsertClientRequest("RS2", "Luigi Verdi", null, null, null, null, null, null, null, null, fair.Id, null));
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("no longer active", await refused.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("installers")]
    [InlineData("operators")]
    [InlineData("client-sources")]
    public async Task Only_an_admin_reads_or_changes_a_list(string list)
    {
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientAs("Sales", tenantId: 43).GetAsync($"/api/admin/{list}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientAs("Sales", tenantId: 43).DeleteAsync($"/api/admin/{list}/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.ClientAs(null).GetAsync($"/api/admin/{list}")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await factory.ClientAs("Admin", tenantId: 43).GetAsync($"/api/admin/{list}?sort=nope")).StatusCode);
    }
}
