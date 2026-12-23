using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Common;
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
            repair = db.Repairs.Single(r => r.TenantId == TenantId && r.Description == "Leak").Id;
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

    /// <summary>A day off is entered, on the calendar, named by the same 409 as a double booking, changed and removed.</summary>
    [Fact]
    public async Task Planning_on_a_day_off_is_named_then_accepted()
    {
        var sales = _factory.ClientAs("Sales", TenantId, StoreId.ToString());
        var day = $"{DateTime.UtcNow.Date.AddDays(40):yyyy-MM-dd}T00:00:00";
        Assert.Equal(HttpStatusCode.BadRequest, (await sales.PostAsJsonAsync("/api/days-off", new { firstDay = day })).StatusCode);
        var added = await sales.PostAsJsonAsync("/api/days-off", new { name = "Stocktaking", firstDay = day });
        var closed = (await added.Content.ReadFromJsonAsync<DayOffDto>())!;

        object Course(bool accept) => new { notes = "Course", date = day, slot = DaySlotCodes.FullDay, installerIds = Installers(), acceptConflicts = accept };
        var refused = await sales.PostAsJsonAsync("/api/appointments/blocks", Course(accept: false));
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var conflict = Assert.Single((await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("conflicts").EnumerateArray());
        Assert.Equal(
            ("Holiday", "Stocktaking", JsonValueKind.Null),
            (conflict.GetProperty("kind").GetString(), conflict.GetProperty("reference").GetString(), conflict.GetProperty("installerId").ValueKind));
        Assert.Equal(HttpStatusCode.OK, (await sales.PostAsJsonAsync("/api/appointments/blocks", Course(accept: true))).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await sales.PutAsJsonAsync($"/api/days-off/{closed.Id}", new { name = "Works outing", firstDay = day })).StatusCode);
        Assert.Equal("Works outing", Assert.Single((await sales.GetFromJsonAsync<List<DayOffDto>>($"/api/days-off/calendar?from={day}&to={day}"))!).Name);
        Assert.Equal(1, (await sales.GetFromJsonAsync<PagedResult<DayOffDto>>("/api/days-off?search=outing"))!.Total);
        Assert.Equal(HttpStatusCode.NoContent, (await sales.DeleteAsync($"/api/days-off/{closed.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sales.DeleteAsync($"/api/days-off/{closed.Id}")).StatusCode);
    }

    private int[] Installers()
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        using var system = db.AsSystem();
        return [.. db.Installers.Where(i => i.TenantId == TenantId).Select(i => i.Id)];
    }

    /// <summary>
    /// An installation and a visit dragged on the calendar reach whoever has it open; a tab opened before the
    /// calendar had visits still hears of the installation, on the address and under the name it knows.
    /// </summary>
    [Fact]
    public async Task A_move_reaches_open_calendars_of_this_and_the_previous_release()
    {
        int installation, visit;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            var client = new Client { TenantId = TenantId, Code = "K2", FullName = "Moved Srl" };
            var planned = new ScheduledInstallation
            {
                TenantId = TenantId, StoreId = StoreId, Date = DateTime.UtcNow.Date.AddDays(20), Slot = DaySlotCodes.FullDay,
                Quote = new Quote { TenantId = TenantId, StoreId = StoreId, Number = 50, CurrentStatus = QuoteStatusCodes.Confirmed, Client = client },
            };
            var booked = new RepairScheduleEntry
            {
                TenantId = TenantId, StoreId = StoreId, Date = DateTime.UtcNow.Date.AddDays(20),
                Repair = new Repair { TenantId = TenantId, StoreId = StoreId, Client = client, Description = "Noise" },
            };
            db.AddRange(planned, booked);
            db.SaveChanges();
            (installation, visit) = (planned.Id, booked.Id);
        }

        HubConnection Watch(string hub) => new HubConnectionBuilder()
            .WithUrl(new Uri(_factory.Server.BaseAddress, $"hubs/{hub}"), options =>
            {
                options.Transports = HttpTransportType.LongPolling;
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Headers[ApiFactory.RoleHeader] = "Sales";
                options.Headers[ApiFactory.TenantHeader] = TenantId.ToString();
                options.Headers[ApiFactory.StoresHeader] = StoreId.ToString();
            })
            .Build();
        await using var now = Watch("calendar");
        await using var before = Watch("installations");
        var changed = new List<AppointmentDto>();
        var both = new TaskCompletionSource();
        var old = new TaskCompletionSource<ScheduledInstallationDto>();
        now.On<AppointmentDto>("AppointmentChanged", a =>
        {
            changed.Add(a);
            if (changed.Count == 2) both.TrySetResult();
        });
        before.On<ScheduledInstallationDto>("InstallationChanged", i => old.TrySetResult(i));
        await now.StartAsync();
        await before.StartAsync();

        var sales = _factory.ClientAs("Sales", TenantId, StoreId.ToString());
        var day = $"{DateTime.UtcNow.Date.AddDays(21):yyyy-MM-dd}T00:00:00";
        Task<HttpResponseMessage> Move(int id, string? slot) =>
            sales.PatchAsJsonAsync($"/api/appointments/{id}/schedule", new { date = day, slot, installerIds = Array.Empty<int>() });

        Assert.Equal(HttpStatusCode.BadRequest, (await Move(installation, null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Move(visit, "Midnight")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Move(installation, DaySlotCodes.FullDay)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Move(visit, null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Move(987654, null)).StatusCode);

        await both.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal([installation, visit], changed.Select(a => a.Id));
        var heard = await old.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal((installation, "50/1", "Moved Srl", changed[0].RowVersion), (heard.Id, heard.QuoteNumber, heard.ClientName, heard.RowVersion));

        var calendar = await sales.GetFromJsonAsync<List<AppointmentDto>>($"/api/appointments?from={day}&to={day}");
        Assert.Equal([("Installation", "50/1"), ("Repair", $"#{changed[1].JobId}")], calendar!.Select(a => (a.Type, a.Reference)));
    }

    /// <summary>A visit that failed is told so with its reason, and its repair is to plan again.</summary>
    [Fact]
    public async Task A_visit_is_not_done_and_its_repair_is_to_plan_again()
    {
        int visit, repair;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            var client = new Client { TenantId = TenantId, Code = "K5", FullName = "Absent Srl" };
            var toVisit = new Repair { TenantId = TenantId, StoreId = StoreId, Client = client, Description = "Hums" };
            var planned = new RepairScheduleEntry { TenantId = TenantId, StoreId = StoreId, Repair = toVisit, Date = DateTime.UtcNow.Date };
            db.Add(planned);
            db.SaveChanges();
            (visit, repair) = (planned.Id, toVisit.Id);
        }

        var sales = _factory.ClientAs("Sales", TenantId, StoreId.ToString());
        var url = $"/api/appointments/{visit}/status";
        Assert.Equal(HttpStatusCode.BadRequest, (await sales.PatchAsJsonAsync(url, new { status = "NotDone" })).StatusCode);

        var said = await sales.PatchAsJsonAsync(url, new { status = "NotDone", reason = "Nobody home" });
        Assert.True(said.StatusCode == HttpStatusCode.OK, await said.Content.ReadAsStringAsync());
        var after = (await said.Content.ReadFromJsonAsync<AppointmentDto>())!;
        Assert.Equal(("NotDone", "Nobody home"), (after.Status, after.StatusReason));

        var waiting = await sales.GetFromJsonAsync<PagedResult<UnscheduledJobDto>>("/api/appointments/unscheduled?search=absent");
        Assert.Equal([$"#{repair}"], waiting!.Items.Select(j => j.Reference));
        Assert.Equal(HttpStatusCode.Conflict, (await sales.PatchAsJsonAsync(url, new { status = "Done", rowVersion = Guid.NewGuid() })).StatusCode);
    }

    /// <summary>What is still to plan is planned from the calendar, leaves the list, and asks when someone is taken.</summary>
    [Fact]
    public async Task A_job_to_plan_is_planned_from_the_calendar()
    {
        int quote, repair, installer;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            var client = new Client { TenantId = TenantId, Code = "K3", FullName = "Waiting Srl" };
            var toInstall = new Quote { TenantId = TenantId, StoreId = StoreId, Number = 60, CurrentStatus = QuoteStatusCodes.Confirmed, Client = client };
            var toVisit = new Repair { TenantId = TenantId, StoreId = StoreId, Client = client, Description = "Drips", Urgent = true };
            var anna = new Installer { TenantId = TenantId, Name = "Anna" };
            db.AddRange(toInstall, toVisit, anna);
            db.SaveChanges();
            (quote, repair, installer) = (toInstall.Id, toVisit.Id, anna.Id);
        }

        var sales = _factory.ClientAs("Sales", TenantId, StoreId.ToString());
        async Task<string[]> ToPlan() =>
            (await sales.GetFromJsonAsync<PagedResult<UnscheduledJobDto>>("/api/appointments/unscheduled?search=waiting"))!
                .Items.Select(j => j.Reference).ToArray();
        Assert.Equal([$"#{repair}", "60/1"], await ToPlan());

        var day = $"{DateTime.UtcNow.Date.AddDays(30):yyyy-MM-dd}T00:00:00";
        var installed = await sales.PostAsJsonAsync(
            "/api/appointments", new { type = "Installation", jobId = quote, date = day, slot = DaySlotCodes.FullDay, installerIds = new[] { installer } });
        Assert.True(installed.StatusCode == HttpStatusCode.OK, await installed.Content.ReadAsStringAsync());
        Assert.Equal(["Anna"], (await installed.Content.ReadFromJsonAsync<AppointmentDto>())!.Installers.Select(i => i.Name));

        var visit = new { type = "Repair", jobId = repair, date = day, installerIds = new[] { installer }, acceptConflicts = false };
        var taken = await sales.PostAsJsonAsync("/api/appointments", visit);
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Contains("60/1", await taken.Content.ReadAsStringAsync());
        Assert.Equal([$"#{repair}"], await ToPlan());

        Assert.Equal(HttpStatusCode.OK, (await sales.PostAsJsonAsync("/api/appointments", visit with { acceptConflicts = true })).StatusCode);
        Assert.Empty(await ToPlan());
    }

    /// <summary>Reserved time over HTTP: what it needs, its life, and the warning it gives whoever plans over it.</summary>
    [Fact]
    public async Task Time_is_reserved_changed_moved_and_given_back()
    {
        int installer, repair;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            var client = new Client { TenantId = TenantId, Code = "K4", FullName = "Later Srl" };
            var carla = new Installer { TenantId = TenantId, Name = "Carla" };
            var toVisit = new Repair { TenantId = TenantId, StoreId = StoreId, Client = client, Description = "Rattles" };
            db.AddRange(carla, toVisit);
            db.SaveChanges();
            (installer, repair) = (carla.Id, toVisit.Id);
        }

        const string blocks = "/api/appointments/blocks";
        var sales = _factory.ClientAs("Sales", TenantId, StoreId.ToString());
        var day = $"{DateTime.UtcNow.Date.AddDays(40):yyyy-MM-dd}T00:00:00";
        var next = $"{DateTime.UtcNow.Date.AddDays(41):yyyy-MM-dd}T00:00:00";
        var people = new[] { installer };

        Assert.Equal(HttpStatusCode.BadRequest, (await sales.PostAsJsonAsync(blocks, new { date = day, slot = DaySlotCodes.FullDay, installerIds = people })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await sales.PostAsJsonAsync(blocks, new { notes = "Course", date = day, slot = DaySlotCodes.FullDay })).StatusCode);

        var created = await sales.PostAsJsonAsync(blocks, new { notes = "Course", date = day, slot = DaySlotCodes.FullDay, installerIds = people });
        Assert.True(created.StatusCode == HttpStatusCode.OK, await created.Content.ReadAsStringAsync());
        var block = (await created.Content.ReadFromJsonAsync<AppointmentDto>())!;
        Assert.Equal(("Block", "Course", null, StoreId), (block.Type, block.Notes, block.JobId, block.StoreId));

        var refused = await sales.PostAsJsonAsync("/api/appointments", new { type = "Repair", jobId = repair, date = day, installerIds = people });
        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        var conflict = Assert.Single((await refused.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("conflicts").EnumerateArray());
        Assert.Equal(("Block", "Course"), (conflict.GetProperty("kind").GetString(), conflict.GetProperty("reference").GetString()));

        var moved = await sales.PatchAsJsonAsync(
            $"/api/appointments/{block.Id}/schedule", new { date = next, slot = DaySlotCodes.FullDay, installerIds = people, rowVersion = block.RowVersion });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        var after = (await moved.Content.ReadFromJsonAsync<AppointmentDto>())!;
        object Change(string rowVersion) =>
            new { notes = "Van service", date = next, slot = DaySlotCodes.FullDay, installerIds = people, halfDays = 3, rowVersion };
        Assert.Equal(HttpStatusCode.Conflict, (await sales.PutAsJsonAsync($"{blocks}/{block.Id}", Change(block.RowVersion))).StatusCode);
        var changed = await sales.PutAsJsonAsync($"{blocks}/{block.Id}", Change(after.RowVersion));
        Assert.Equal(("Van service", 3), ((await changed.Content.ReadFromJsonAsync<AppointmentDto>()) is { } c ? (c.Notes, c.HalfDays) : default));

        Assert.Equal(HttpStatusCode.NoContent, (await sales.DeleteAsync($"{blocks}/{block.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await sales.DeleteAsync($"{blocks}/{block.Id}")).StatusCode);
    }
}
