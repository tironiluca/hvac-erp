using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Api.Tests;

/// <summary>
/// A quote's follow-ups over HTTP, from the recall that adds one to the dashboard that asks for it:
/// date-only values, the caller as owner, the list filter. Seeded in a company of its own.
/// </summary>
public class QuoteFollowUpsApiTests : IClassFixture<ApiFactory>
{
    private const int TenantId = 83;
    private const int StoreId = 95;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly ApiFactory _factory;
    private readonly int _quoteId;

    public QuoteFollowUpsApiTests(ApiFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        using var system = db.AsSystem();
        if (!db.Tenants.Any(t => t.Id == TenantId))
        {
            var id = Guid.Parse(ApiFactory.DefaultUserId);
            var user = db.Users.Find(id) ?? db.Users.Add(new AppUser { Id = id, Email = "sales@example.com", DisplayName = "Sales" }).Entity;
            db.Tenants.Add(new Tenant { Id = TenantId, Name = "Follow-ups" });
            db.Stores.Add(new Store { Id = StoreId, TenantId = TenantId, Name = "Main" });
            db.TenantMemberships.Add(new TenantMembership { TenantId = TenantId, User = user, Role = UserRole.Sales, AllStores = true });
            db.Quotes.Add(new Quote
            {
                TenantId = TenantId, StoreId = StoreId, Number = 1, CurrentStatus = QuoteStatusCodes.Draft,
                Client = new Client { TenantId = TenantId, Code = "F1", FullName = "Chased Srl", Phone = "02 1" },
            });
            db.SaveChanges();
        }
        _quoteId = db.Quotes.Single(q => q.TenantId == TenantId).Id;
    }

    [Fact]
    public async Task From_a_recall_to_the_dashboard_and_done()
    {
        var sales = _factory.ClientAs("Sales", TenantId, StoreId.ToString());
        var followUps = $"/api/quotes/{_quoteId}/follow-ups";
        async Task<DashboardFollowUpsDto> Due(string today) =>
            (await sales.GetFromJsonAsync<DashboardDto>($"/api/dashboard?today={today}", Json))!.FollowUps;
        async Task<int> Listed(string by) =>
            (await sales.GetFromJsonAsync<PagedResult<QuoteListItemDto>>($"/api/quotes?followUpBy={by}&followUpMine=true", Json))!.Total;

        // The SPA sends a picked day without a zone; it must stay that day.
        var recall = await sales.PostAsJsonAsync($"/api/quotes/{_quoteId}/recall", new { notes = "After the holidays", followUpDate = "2027-01-08T00:00:00" });
        Assert.Equal(HttpStatusCode.NoContent, recall.StatusCode);

        Assert.Empty((await Due("2027-01-07")).Items);
        Assert.Equal((0, 1), (await Listed("2027-01-07"), await Listed("2027-01-08")));
        var due = Assert.Single((await Due("2027-01-08")).Items);
        Assert.Equal(("Chased Srl", "After the holidays", new DateTime(2027, 1, 8)), (due.ClientName, due.Note, due.DueDate));

        // The day after, it is overdue: for the count of what needs attention and for its list, whoever asks.
        async Task<(int, int)> Overdue(string today) => (
            (await sales.GetFromJsonAsync<List<AttentionDto>>($"/api/dashboard/attention?today={today}"))!.Single(a => a.Kind == "OverdueFollowUps").Count,
            (await sales.GetFromJsonAsync<PagedResult<QuoteListItemDto>>($"/api/quotes?attention=OverdueFollowUps&today={today}", Json))!.Total);
        Assert.Equal((0, 0), await Overdue("2027-01-08"));
        Assert.Equal((1, 1), await Overdue("2027-01-09"));

        var owner = Assert.Single((await sales.GetFromJsonAsync<List<FollowUpOwnerDto>>($"{followUps}/owners"))!);
        var moved = await sales.PutAsJsonAsync($"{followUps}/{due.Id}", new { dueDate = "2027-01-15", note = "Moved", ownerId = owner.Id });
        Assert.Equal(new DateTime(2027, 1, 15), (await moved.Content.ReadFromJsonAsync<QuoteFollowUpDto>(Json))!.DueDate);

        var done = await sales.PostAsync($"{followUps}/{due.Id}/done", null);
        Assert.NotNull((await done.Content.ReadFromJsonAsync<QuoteFollowUpDto>(Json))!.DoneAt);
        Assert.Empty((await Due("2027-02-01")).Items);
        var reopened = await sales.DeleteAsync($"{followUps}/{due.Id}/done");
        Assert.Null((await reopened.Content.ReadFromJsonAsync<QuoteFollowUpDto>(Json))!.DoneAt);

        Assert.Equal(HttpStatusCode.NoContent, (await sales.DeleteAsync($"{followUps}/{due.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sales.PostAsync($"{followUps}/{due.Id}/done", null)).StatusCode);
    }

    [Fact]
    public async Task A_missing_day_or_an_owner_from_outside_is_a_400()
    {
        var sales = _factory.ClientAs("Sales", TenantId, StoreId.ToString());

        Assert.Equal(HttpStatusCode.BadRequest, (await sales.PostAsJsonAsync($"/api/quotes/{_quoteId}/follow-ups", new { note = "When?" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await sales.PostAsJsonAsync(
            $"/api/quotes/{_quoteId}/follow-ups", new { dueDate = "2027-01-08", ownerId = Guid.NewGuid() })).StatusCode);
    }
}
