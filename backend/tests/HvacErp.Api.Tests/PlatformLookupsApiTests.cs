using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Api.Tests;

/// <summary>The platform administrator's editor for the shared lookups over HTTP, and what the app then reads.</summary>
public class PlatformLookupsApiTests : IClassFixture<ApiFactory>
{
    private const string Code = "PlatformApiProbe";
    private readonly ApiFactory _factory;

    public PlatformLookupsApiTests(ApiFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!db.DaySlots.Any(s => s.Code == Code))
        {
            db.DaySlots.AddRange(
                new DaySlot { Code = Code, Label = "Evening", SortOrder = 9 },
                new DaySlot { Code = DaySlotCodes.Morning, Label = "Morning", SortOrder = 1 });
            db.SaveChanges();
        }
    }

    private HttpClient PlatformAdmin() => _factory.ClientAs("Sales", platformAdmin: true);

    [Fact]
    public async Task A_retired_entry_stays_in_the_editor_and_is_flagged_in_the_apps_list()
    {
        var saved = await PlatformAdmin().PutAsJsonAsync(
            $"/api/platform/lookups/day-slots/{Code}", new UpdateStructuralLookupRequest(" Late evening ", null, "#ab47bc", 4, Active: false));

        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        var row = await saved.Content.ReadFromJsonAsync<StructuralLookupDto>();
        Assert.Equal(new StructuralLookupDto(Code, "Late evening", null, "#AB47BC", 4, false, false), row);
        var editor = await PlatformAdmin().GetFromJsonAsync<List<StructuralLookupDto>>("/api/platform/lookups/day-slots");
        Assert.Contains(editor!, r => r.Code == Code && !r.Active);
        Assert.Contains(editor!, r => r.Code == DaySlotCodes.Morning && r.Required);
        // The app still lists it, flagged, so records that use it can show it; pickers offer it only to them.
        var app = await _factory.ClientAs("Sales").GetFromJsonAsync<List<LookupItemDto>>("/api/lookups/day-slots");
        Assert.Contains(app!, r => r.Code == Code && !r.Active && r.Label == "Late evening");
    }

    [Theory]
    [InlineData("/api/platform/lookups/day-slots/Morning", HttpStatusCode.BadRequest, "cannot be retired")]
    [InlineData("/api/platform/lookups/day-slots/Nope", HttpStatusCode.NotFound, "Nope")]
    [InlineData("/api/platform/lookups/colours/Morning", HttpStatusCode.NotFound, "colours")]
    public async Task Retiring_a_required_code_or_an_unknown_row_is_refused(string url, HttpStatusCode expected, string reason)
    {
        var response = await PlatformAdmin().PutAsJsonAsync(url, new UpdateStructuralLookupRequest("Morning", null, null, 1, Active: false));

        Assert.Equal(expected, response.StatusCode);
        Assert.Contains(reason, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task The_kinds_are_listed()
    {
        var kinds = await PlatformAdmin().GetFromJsonAsync<List<string>>("/api/platform/lookups");

        Assert.Equal(["repair-statuses", "quote-statuses", "vat-options", "day-slots", "quote-departments", "duct-system-types",
            "refrigerants", "fgas-record-types"], kinds);
    }

    [Fact]
    public async Task A_refrigerant_is_added_once_and_its_warming_potential_changes()
    {
        const string url = "/api/platform/lookups/refrigerants";
        var added = await PlatformAdmin().PostAsJsonAsync(url, new CreateRefrigerantRequest(" r-999x ", "Probe", 12.5m, "a2l"));

        Assert.Equal(new StructuralLookupDto("R999x", "Probe", null, null, 10, true, false, 12.5m), await added.Content.ReadFromJsonAsync<StructuralLookupDto>());
        Assert.Equal(HttpStatusCode.Conflict, (await PlatformAdmin().PostAsJsonAsync(url, new CreateRefrigerantRequest("R999X", "Again", 1m, null))).StatusCode);
        foreach (var wrong in new[] { new CreateRefrigerantRequest("R/1", "Slash", 1m, null), new CreateRefrigerantRequest("R1", "Below", -1m, null) })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await PlatformAdmin().PostAsJsonAsync(url, wrong)).StatusCode);
        }

        var renamed = await PlatformAdmin().PutAsJsonAsync($"{url}/R999x", new UpdateStructuralLookupRequest("Renamed", null, null, 10, true));
        Assert.Equal(12.5m, (await renamed.Content.ReadFromJsonAsync<StructuralLookupDto>())!.Gwp);
        var revised = await PlatformAdmin().PutAsJsonAsync($"{url}/R999x", new UpdateStructuralLookupRequest("Renamed", null, null, 10, true, 13m));
        Assert.Equal(13m, (await revised.Content.ReadFromJsonAsync<StructuralLookupDto>())!.Gwp);
    }
}
