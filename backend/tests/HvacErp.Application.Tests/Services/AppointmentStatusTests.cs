using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Scheduling;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>How far an appointment has come, and what follows from it for planning.</summary>
public class AppointmentStatusTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly RecordingCalendarNotifier _notifier = new();
    private readonly InstallationService _installations;
    private readonly RepairService _repairs;
    private readonly AppointmentService _sut;
    private readonly Quote _quote;
    private readonly Repair _repair;
    private readonly Installer _luigi = new() { Name = "Luigi", Crew = 1 };

    private static DateTime Today => DateTime.UtcNow.Date;

    public AppointmentStatusTests()
    {
        TestDb.SeedDaySlots(_db);
        var client = TestDb.AddClient(_db);
        _quote = new Quote { ClientId = client.Id, Number = 12, Version = 3, CurrentStatus = QuoteStatusCodes.Confirmed };
        _repair = new Repair { ClientId = client.Id, Description = "Leak" };
        _db.AddRange(_luigi, _quote, _repair);
        _db.SaveChanges();
        var user = new FakeCurrentUser("planner@example.com");
        _installations = new InstallationService(_db, user, _notifier);
        _repairs = new RepairService(_db, user, notifier: _notifier);
        _sut = TestDb.CalendarOf(_db, _notifier);
    }

    private async Task<int> InstallationAsync(DateTime? date = null, bool accept = false) =>
        (await _installations.CreateAsync(new UpsertScheduledInstallationRequest(
            _quote.Id, date ?? Today, DaySlotCodes.FullDay, null, [_luigi.Id], AcceptConflicts: accept))).Id;

    private async Task<int> VisitAsync(DateTime? date = null) =>
        (await _repairs.AddScheduleEntryAsync(_repair.Id, new SaveRepairScheduleEntryRequest(_luigi.Id, date ?? Today, null))).Id;

    private Task<AppointmentDto> SetAsync(int id, string status, string? reason = null, string? rowVersion = null, bool accept = false) =>
        _sut.SetStatusAsync(id, new SetAppointmentStatusRequest(status, reason, rowVersion, accept));

    private async Task<string[]> ToPlanAsync() =>
        (await _sut.ListUnscheduledAsync(new UnscheduledJobQuery())).Items.Select(j => j.Reference).ToArray();

    [Fact]
    public async Task It_goes_from_planned_to_done_and_open_calendars_hear_of_it()
    {
        var id = await InstallationAsync();
        var planned = (await _sut.GetCalendarAsync(Today, Today)).Single();
        Assert.Equal((AppointmentStatusCodes.Planned, null), (planned.Status, planned.StatusAt));

        foreach (var status in new[] { AppointmentStatusCodes.EnRoute, AppointmentStatusCodes.InProgress, AppointmentStatusCodes.Done })
        {
            Assert.Equal(status, (await SetAsync(id, status)).Status);
            Assert.Equal(status, _notifier.Changed[^1].Status);
        }

        var done = await _installations.GetByIdAsync(id);
        Assert.Equal(AppointmentStatusCodes.Done, done.Status);
        Assert.NotNull(done.StatusAt);
        Assert.Equal("planner@example.com", done.UpdatedBy);

        var told = _notifier.Changed.Count;
        Assert.Equal(done.StatusAt, (await SetAsync(id, AppointmentStatusCodes.Done)).StatusAt);
        Assert.Equal(told, _notifier.Changed.Count);

        var again = await SetAsync(id, AppointmentStatusCodes.Planned);
        Assert.Null(again.StatusAt);
    }

    [Fact]
    public async Task Not_done_says_why()
    {
        var id = await VisitAsync();
        foreach (var reason in new[] { null, "  " })
        {
            Assert.Equal("Say why it was not done.",
                (await Assert.ThrowsAsync<BusinessRuleException>(() => SetAsync(id, AppointmentStatusCodes.NotDone, reason))).Message);
        }

        await Assert.ThrowsAsync<BusinessRuleException>(() => SetAsync(id, AppointmentStatusCodes.NotDone, new string('x', 501)));

        Assert.Equal("Nobody home", (await SetAsync(id, AppointmentStatusCodes.NotDone, " Nobody home ")).StatusReason);
        var visit = Assert.Single((await _repairs.GetByIdAsync(_repair.Id)).ScheduleEntries);
        Assert.Equal((AppointmentStatusCodes.NotDone, "Nobody home"), (visit.Status, visit.StatusReason));

        // The reason goes with the status, whatever is sent along.
        Assert.Null((await SetAsync(id, AppointmentStatusCodes.Done, "Nobody home")).StatusReason);
    }

    [Fact]
    public async Task Some_statuses_are_refused()
    {
        var later = await VisitAsync(Today.AddDays(3));
        foreach (var status in new[] { AppointmentStatusCodes.EnRoute, AppointmentStatusCodes.InProgress, AppointmentStatusCodes.Done })
        {
            Assert.StartsWith("It is planned for a later day.",
                (await Assert.ThrowsAsync<BusinessRuleException>(() => SetAsync(later, status))).Message);
        }

        Assert.StartsWith("'Cancelled' is not a status", (await Assert.ThrowsAsync<BusinessRuleException>(() => SetAsync(later, "Cancelled"))).Message);
        // Called off beforehand.
        Assert.Equal(AppointmentStatusCodes.NotDone, (await SetAsync(later, AppointmentStatusCodes.NotDone, "Postponed")).Status);

        var block = await new TimeBlockService(_db, new FakeCurrentUser(), _notifier).CreateAsync(
            new SaveTimeBlockRequest("Course", Today.AddDays(9), DaySlotCodes.FullDay, [_luigi.Id]));
        Assert.Equal("Reserved time has no status.",
            (await Assert.ThrowsAsync<BusinessRuleException>(() => SetAsync(block.Id, AppointmentStatusCodes.Done))).Message);
        await Assert.ThrowsAsync<NotFoundException>(() => SetAsync(999, AppointmentStatusCodes.Done));
    }

    [Fact]
    public async Task What_was_not_done_frees_its_people_and_its_job_is_to_plan_again()
    {
        var installation = await InstallationAsync();
        var visit = await VisitAsync(Today.AddDays(1));
        Assert.Empty(await ToPlanAsync());

        await SetAsync(installation, AppointmentStatusCodes.NotDone, "Rain");
        await SetAsync(visit, AppointmentStatusCodes.NotDone, "Nobody home");
        Assert.Equal([$"#{_repair.Id}", "12/3"], (await ToPlanAsync()).Order());

        // Same day, same person, and not "one more": the first one did not count.
        var second = await InstallationAsync();
        Assert.Equal([$"#{_repair.Id}"], await ToPlanAsync());

        // Taking it back would book Luigi twice.
        var conflict = await Assert.ThrowsAsync<ScheduleConflictException>(() => SetAsync(installation, AppointmentStatusCodes.Done));
        Assert.Equal("12/3", Assert.Single(conflict.Conflicts).Reference);
        Assert.Equal(AppointmentStatusCodes.Done, (await SetAsync(installation, AppointmentStatusCodes.Done, accept: true)).Status);
        Assert.NotEqual(installation, second);
    }

    [Fact]
    public async Task What_is_over_keeps_its_time_and_people()
    {
        var installation = await InstallationAsync();
        var visit = await VisitAsync(Today.AddDays(1));
        await SetAsync(installation, AppointmentStatusCodes.Done);
        await SetAsync(visit, AppointmentStatusCodes.NotDone, "Nobody home");

        foreach (var (id, slot) in new[] { (installation, DaySlotCodes.FullDay), (visit, null) })
        {
            var refused = await Assert.ThrowsAsync<BusinessRuleException>(() =>
                _sut.RescheduleAsync(id, new RescheduleAppointmentRequest(Today.AddDays(5), slot, [_luigi.Id], null)));
            Assert.StartsWith("This appointment is over.", refused.Message);
            _db.ChangeTracker.Clear(); // as the next request would find it
        }

        await Assert.ThrowsAsync<BusinessRuleException>(() => _installations.UpdateAsync(
            installation, new UpsertScheduledInstallationRequest(_quote.Id, Today, DaySlotCodes.FullDay, null, [])));
        _db.ChangeTracker.Clear();
        var noted = await _installations.UpdateAsync(
            installation, new UpsertScheduledInstallationRequest(_quote.Id, Today, DaySlotCodes.FullDay, "Keys returned", [_luigi.Id]));
        Assert.Equal(("Keys returned", AppointmentStatusCodes.Done), (noted.Notes, noted.Status));
        var notedVisit = await _repairs.UpdateScheduleEntryAsync(
            _repair.Id, visit, new SaveRepairScheduleEntryRequest(_luigi.Id, Today.AddDays(1), "Left a note"));
        Assert.Equal(("Left a note", AppointmentStatusCodes.NotDone), (notedVisit.Notes, notedVisit.Status));

        await SetAsync(installation, AppointmentStatusCodes.Planned);
        var moved = await _sut.RescheduleAsync(installation, new RescheduleAppointmentRequest(Today.AddDays(5), DaySlotCodes.FullDay, [_luigi.Id], null));
        Assert.Equal(Today.AddDays(5), moved.Date);
    }

    [Fact]
    public async Task Moved_to_another_time_it_is_planned_again()
    {
        var installation = await InstallationAsync();
        var visit = await VisitAsync(Today.AddDays(1));
        await SetAsync(installation, AppointmentStatusCodes.InProgress);
        await SetAsync(visit, AppointmentStatusCodes.EnRoute);

        // Who goes is not when.
        var alone = await _sut.RescheduleAsync(installation, new RescheduleAppointmentRequest(Today, DaySlotCodes.FullDay, [], null));
        Assert.Equal(AppointmentStatusCodes.InProgress, alone.Status);

        var later = await _sut.RescheduleAsync(installation, new RescheduleAppointmentRequest(Today.AddDays(2), DaySlotCodes.FullDay, [], null));
        Assert.Equal((AppointmentStatusCodes.Planned, null), (later.Status, later.StatusAt));
        var timed = await _sut.RescheduleAsync(visit, new RescheduleAppointmentRequest(Today.AddDays(1), DaySlotCodes.Morning, [_luigi.Id], null));
        Assert.Equal(AppointmentStatusCodes.Planned, timed.Status);
    }

    [Fact]
    public async Task A_status_said_of_what_someone_else_changed_first_is_refused()
    {
        var id = await VisitAsync();
        var seen = (await _sut.GetCalendarAsync(Today, Today)).Single().RowVersion;
        var after = await SetAsync(id, AppointmentStatusCodes.EnRoute, rowVersion: seen);

        await Assert.ThrowsAsync<ConflictException>(() => SetAsync(id, AppointmentStatusCodes.Done, rowVersion: seen));
        Assert.Equal(AppointmentStatusCodes.Done, (await SetAsync(id, AppointmentStatusCodes.Done, rowVersion: after.RowVersion)).Status);
    }

    [Fact]
    public async Task The_list_of_installations_is_filtered_by_status()
    {
        var id = await InstallationAsync();
        await SetAsync(id, AppointmentStatusCodes.NotDone, "Rain");
        await InstallationAsync(Today.AddDays(1));

        var notDone = Assert.Single((await _installations.ListAsync(new InstallationListQuery { Status = AppointmentStatusCodes.NotDone })).Items);
        Assert.Equal((id, "Rain"), (notDone.Id, notDone.StatusReason));
        Assert.Equal(2, (await _installations.ListAsync(new InstallationListQuery())).Total);
    }
}
