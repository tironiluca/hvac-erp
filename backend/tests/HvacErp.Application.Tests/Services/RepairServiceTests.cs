using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

public class RepairServiceTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly RepairService _sut;
    private readonly Client _client;
    private readonly ServiceItem _labour;

    public RepairServiceTests()
    {
        _client = TestDb.AddClient(_db);
        _labour = new ServiceItem { Name = "Hourly labour", Price = 45m };
        _db.ServiceItems.Add(_labour);
        _db.SaveChanges();
        _sut = new RepairService(_db, new FakeCurrentUser("tech@example.com"));
    }

    private UpsertRepairRequest Request(RepairType type = RepairType.Repair, bool urgent = true, bool predisposed = false) => new(
        ClientId: _client.Id,
        QuoteId: null,
        Type: type,
        Brand: "Daikin",
        Description: "Unit not cooling",
        Urgent: urgent,
        Predisposed: predisposed,
        AllInclusive: false,
        UnitCount: 1,
        SplitCount: 2,
        Rounding: 5m,
        InstallationDate: null,
        ServiceItems: [new RepairServiceItemInput(_labour.Id, 2m)]);

    [Fact]
    public async Task Repair_keeps_requested_flags_and_snapshots_service_prices()
    {
        var created = await _sut.CreateAsync(Request());

        Assert.True(created.Urgent);
        Assert.False(created.Predisposed);
        Assert.Equal(RepairStatusCodes.New, created.Status);
        var line = Assert.Single(created.ServiceItems);
        Assert.Equal(45m, line.UnitPrice);
        Assert.Equal(2m * 45m + 5m, created.Total);
    }

    [Fact]
    public async Task Revision_forces_not_urgent_and_predisposed()
    {
        var created = await _sut.CreateAsync(Request(RepairType.Revision, urgent: true, predisposed: false));

        Assert.False(created.Urgent);
        Assert.True(created.Predisposed);
    }

    [Fact]
    public async Task Update_replaces_service_lines_rather_than_appending()
    {
        var created = await _sut.CreateAsync(Request());

        var updated = await _sut.UpdateAsync(created.Id, Request() with
        {
            ServiceItems = [new RepairServiceItemInput(_labour.Id, 1m)]
        });

        Assert.Equal(1m, Assert.Single(updated.ServiceItems).Quantity);
    }

    [Fact]
    public async Task Status_change_updates_status_and_appends_stamped_history()
    {
        SeedStatuses();
        var created = await _sut.CreateAsync(Request());

        await _sut.ChangeStatusAsync(created.Id, new ChangeRepairStatusRequest(RepairStatusCodes.Scheduled));
        await _sut.ChangeStatusAsync(created.Id, new ChangeRepairStatusRequest(RepairStatusCodes.InProgress));

        var detail = await _sut.GetByIdAsync(created.Id);
        Assert.Equal(RepairStatusCodes.InProgress, detail.Status);
        Assert.Equal([RepairStatusCodes.Scheduled, RepairStatusCodes.InProgress], detail.StatusEvents.Select(e => e.Status));
        Assert.All(detail.StatusEvents, e => Assert.Equal("tech@example.com", e.ChangedBy));
    }

    private void SeedStatuses()
    {
        _db.RepairStatuses.AddRange(
            new RepairStatus { Code = RepairStatusCodes.New, Label = "New" },
            new RepairStatus { Code = RepairStatusCodes.Scheduled, Label = "Scheduled" },
            new RepairStatus { Code = RepairStatusCodes.InProgress, Label = "In progress" },
            new RepairStatus { Code = RepairStatusCodes.Closed, Label = "Closed", Active = false });
        _db.SaveChanges();
    }

    [Fact]
    public async Task A_repair_keeps_a_retired_status_but_cannot_be_moved_to_one()
    {
        SeedStatuses();
        var repair = await _sut.CreateAsync(Request());

        var refused = await Assert.ThrowsAsync<BusinessRuleException>(
            () => _sut.ChangeStatusAsync(repair.Id, new ChangeRepairStatusRequest(RepairStatusCodes.Closed)));
        Assert.Contains("no longer offered", refused.Message);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ChangeStatusAsync(repair.Id, new ChangeRepairStatusRequest("Nope")));

        await _sut.ChangeStatusAsync(repair.Id, new ChangeRepairStatusRequest(RepairStatusCodes.Scheduled));
        _db.RepairStatuses.Single(s => s.Code == RepairStatusCodes.Scheduled).Active = false;
        await _db.SaveChangesAsync();
        // Saving the status it already has is not a new choice.
        await _sut.ChangeStatusAsync(repair.Id, new ChangeRepairStatusRequest(RepairStatusCodes.Scheduled));
        Assert.Equal(RepairStatusCodes.Scheduled, (await _sut.GetByIdAsync(repair.Id)).Status);
    }

    [Fact]
    public async Task Bulk_status_change_moves_each_repair_once_and_stamps_only_the_ones_that_change()
    {
        SeedStatuses();
        var first = await _sut.CreateAsync(Request());
        var second = await _sut.CreateAsync(Request());
        await _sut.ChangeStatusAsync(second.Id, new ChangeRepairStatusRequest(RepairStatusCodes.Scheduled));

        var result = await _sut.ChangeStatusesAsync(new ChangeRepairStatusesRequest([first.Id, second.Id, first.Id], RepairStatusCodes.Scheduled));

        Assert.Equal(new BulkStatusChangeResult(Changed: 1, Unchanged: 1), result);
        var moved = await _sut.GetByIdAsync(first.Id);
        Assert.Equal(RepairStatusCodes.Scheduled, moved.Status);
        var stamp = Assert.Single(moved.StatusEvents);
        Assert.Equal((RepairStatusCodes.Scheduled, "tech@example.com"), (stamp.Status, stamp.ChangedBy));
        Assert.Single((await _sut.GetByIdAsync(second.Id)).StatusEvents);
    }

    [Theory]
    [InlineData("Nonsense")]
    [InlineData(RepairStatusCodes.Closed)] // retired
    public async Task Bulk_status_change_refuses_a_status_that_is_unknown_or_retired(string status)
    {
        SeedStatuses();
        var created = await _sut.CreateAsync(Request());

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ChangeStatusesAsync(new ChangeRepairStatusesRequest([created.Id], status)));
        Assert.Equal(RepairStatusCodes.New, (await _sut.GetByIdAsync(created.Id)).Status);
    }

    [Fact]
    public async Task Bulk_status_change_needs_between_one_and_the_limit_of_repairs()
    {
        SeedStatuses();

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ChangeStatusesAsync(new ChangeRepairStatusesRequest([], RepairStatusCodes.Scheduled)));
        var tooMany = Enumerable.Range(1, ChangeRepairStatusesRequest.MaxIds + 1).ToList();
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ChangeStatusesAsync(new ChangeRepairStatusesRequest(tooMany, RepairStatusCodes.Scheduled)));
    }

    [Fact]
    public async Task Bulk_status_change_is_all_or_nothing_when_a_repair_is_missing_or_in_another_store()
    {
        var database = $"bulk-{Guid.NewGuid():N}";
        var store1 = TestDb.Create(FixedTenantContext.For(1, 1), database);
        var store2 = TestDb.Create(FixedTenantContext.For(1, 2), database);
        store1.RepairStatuses.Add(new RepairStatus { Code = RepairStatusCodes.Scheduled, Label = "Scheduled" });
        var client = TestDb.AddClient(store1);
        var mine = new Repair { ClientId = client.Id, Description = "Leak" };
        store1.Repairs.Add(mine);
        await store1.SaveChangesAsync();
        var theirs = new Repair { ClientId = client.Id, Description = "Noise" };
        store2.Repairs.Add(theirs);
        await store2.SaveChangesAsync();
        var sut = new RepairService(store1, new FakeCurrentUser("tech@example.com"));

        var refused = await Assert.ThrowsAsync<NotFoundException>(() =>
            sut.ChangeStatusesAsync(new ChangeRepairStatusesRequest([mine.Id, theirs.Id, 999], RepairStatusCodes.Scheduled)));

        Assert.Contains($"'{theirs.Id}, 999'", refused.Message);
        var reread = TestDb.Create(FixedTenantContext.For(1, 1), database);
        Assert.Equal(RepairStatusCodes.New, reread.Repairs.Single(r => r.Id == mine.Id).Status);
    }

    [Fact]
    public async Task Schedule_entry_resolves_the_installer_name()
    {
        var installer = new Installer { Name = "Luigi" };
        _db.Installers.Add(installer);
        _db.SaveChanges();
        var created = await _sut.CreateAsync(Request());

        var entry = await _sut.AddScheduleEntryAsync(created.Id, new SaveRepairScheduleEntryRequest(installer.Id, DateTime.UtcNow.AddDays(1), "AM"));

        Assert.Equal("Luigi", entry.InstallerName);
    }

    [Fact]
    public async Task Unknown_client_or_service_item_is_not_found()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.CreateAsync(Request() with { ClientId = 999 }));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.CreateAsync(Request() with
        {
            ServiceItems = [new RepairServiceItemInput(999, 1m)]
        }));
    }
}
