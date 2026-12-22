using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Api.Tests;

/// <summary>
/// Booking someone twice over HTTP: the 409 the SPA tells apart from "someone else moved it" by its
/// <c>conflicts</c>, the confirmation, and a repair visit's life. Seeded in a company of its own.
/// </summary>
public class ScheduleConflictsApiTests : IClassFixture<ApiFactory>
{
    private const int TenantId = 84;
    private const int StoreId = 96;
    private readonly ApiFactory _factory;

    public ScheduleConflictsApiTests(ApiFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        using var system = db.AsSystem();
        if (db.Tenants.Any(t => t.Id == TenantId)) return;

        var id = Guid.Parse(ApiFactory.DefaultUserId);
        var user = db.Users.Find(id) ?? db.Users.Add(new AppUser { Id = id, Email = "sales@example.com", DisplayName = "Sales" }).Entity;
        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Conflicts" });
        db.Stores.Add(new Store { Id = StoreId, TenantId = TenantId, Name = "Main" });
        db.TenantMemberships.Add(new TenantMembership { TenantId = TenantId, User = user, Role = UserRole.Sales, AllStores = true });
        db.Installers.Add(new Installer { TenantId = TenantId, Name = "Luigi" });
        if (!db.DaySlots.Any()) db.DaySlots.Add(new DaySlot { Code = DaySlotCodes.FullDay, Label = "Full day" });
        var client = new Client { TenantId = TenantId, Code = "K1", FullName = "Booked Srl" };
        foreach (var number in new[] { 1, 2 })
        {
            db.Quotes.Add(new Quote
            {
                TenantId = TenantId, StoreId = StoreId, Number = number, CurrentStatus = QuoteStatusCodes.Confirmed, Client = client,
            });
        }
        db.Repairs.Add(new Repair { TenantId = TenantId, StoreId = StoreId, Client = client, Description = "Leak" });
        db.SaveChanges();
    }

    [Fact]
    public async Task A_double_booking_is_named_then_accepted()
    {
        int luigi, repair;
        List<int> quotes;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            luigi = db.Installers.Single(i => i.TenantId == TenantId).Id;
            repair = db.Repairs.Single(r => r.TenantId == TenantId).Id;
            quotes = [.. db.Quotes.Where(q => q.TenantId == TenantId).OrderBy(q => q.Number).Select(q => q.Id)];
        }
        var sales = _factory.ClientAs("Sales", TenantId, StoreId.ToString());
        var day = $"{DateTime.UtcNow.Date.AddDays(7):yyyy-MM-dd}T00:00:00";
        object Plan(int quoteId, bool accept = false) =>
            new { quoteId, date = day, slot = DaySlotCodes.FullDay, installerIds = new[] { luigi }, acceptConflicts = accept };

        Assert.Equal(HttpStatusCode.Created, (await sales.PostAsJsonAsync("/api/installations", Plan(quotes[0]))).StatusCode);

        var refused = await sales.PostAsJsonAsync("/api/installations", Plan(quotes[1]));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var problem = await refused.Content.ReadFromJsonAsync<JsonElement>();
        var conflict = Assert.Single(problem.GetProperty("conflicts").EnumerateArray());
        Assert.Equal(
            ("Luigi", "Installation", "FullDay", "1/1", "Booked Srl"),
            (conflict.GetProperty("installerName").GetString(), conflict.GetProperty("kind").GetString(), conflict.GetProperty("slot").GetString(),
                conflict.GetProperty("reference").GetString(), conflict.GetProperty("clientName").GetString()));

        var accepted = await sales.PostAsJsonAsync("/api/installations", Plan(quotes[1], accept: true));
        Assert.Equal(HttpStatusCode.Created, accepted.StatusCode);
        var second = (await accepted.Content.ReadFromJsonAsync<ScheduledInstallationDto>())!;

        // The other 409, someone else moved it first, carries no conflicts even when the crew is booked too.
        var stale = await sales.PatchAsJsonAsync($"/api/installations/{second.Id}/schedule",
            new { date = day, slot = DaySlotCodes.FullDay, installerIds = new[] { luigi }, rowVersion = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.Conflict, stale.StatusCode);
        Assert.False((await stale.Content.ReadFromJsonAsync<JsonElement>()).TryGetProperty("conflicts", out _));

        var visits = $"/api/repairs/{repair}/schedule";
        Assert.Equal(HttpStatusCode.Conflict, (await sales.PostAsJsonAsync(visits, new { installerId = luigi, date = day })).StatusCode);
        var added = await sales.PostAsJsonAsync(visits, new { installerId = (int?)null, date = day });
        var visit = (await added.Content.ReadFromJsonAsync<RepairScheduleEntryDto>())!;
        var changed = await sales.PutAsJsonAsync($"{visits}/{visit.Id}", new { installerId = luigi, date = day, notes = "PM", acceptConflicts = true });
        Assert.Equal("Luigi", (await changed.Content.ReadFromJsonAsync<RepairScheduleEntryDto>())!.InstallerName);
        Assert.Equal(HttpStatusCode.NoContent, (await sales.DeleteAsync($"{visits}/{visit.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sales.DeleteAsync($"{visits}/{visit.Id}")).StatusCode);
    }
}
