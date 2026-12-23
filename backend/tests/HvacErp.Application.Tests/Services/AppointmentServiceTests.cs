using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Scheduling;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>The calendar: installations and repair visits read together, and each moved under its own rules.</summary>
public class AppointmentServiceTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly RecordingCalendarNotifier _notifier = new();
    private readonly InstallationService _installations;
    private readonly RepairService _repairs;
    private readonly AppointmentService _sut;
    private readonly Quote _quote;
    private readonly Repair _repair;
    private readonly Installer _luigi = new() { Name = "Luigi", Crew = 1 };
    private readonly Installer _mario = new() { Name = "Mario", Crew = 1 };

    private static DateTime Tomorrow => DateTime.UtcNow.Date.AddDays(1);

    public AppointmentServiceTests()
    {
        TestDb.SeedDaySlots(_db);
        var client = TestDb.AddClient(_db); // in Milano
        _quote = new Quote { ClientId = client.Id, Number = 12, Version = 3, CurrentStatus = QuoteStatusCodes.Confirmed, InstallationCity = "Monza" };
        _repair = new Repair { ClientId = client.Id, Description = "Leak" };
        _db.AddRange(_luigi, _mario, _quote, _repair);
        _db.SaveChanges();
        var user = new FakeCurrentUser("planner@example.com");
        _installations = new InstallationService(_db, user, _notifier);
        _repairs = new RepairService(_db, user, notifier: _notifier);
        _sut = new AppointmentService(_db, _installations, _repairs);
    }

    private async Task<int> VisitAsync(int? installerId = null, DateTime? date = null) =>
        (await _repairs.AddScheduleEntryAsync(_repair.Id, new SaveRepairScheduleEntryRequest(installerId, date ?? Tomorrow, "Ring twice"))).Id;

    private async Task<int> InstallationAsync(string slot = DaySlotCodes.Morning, params int[] installerIds) =>
        (await _installations.CreateAsync(new UpsertScheduledInstallationRequest(_quote.Id, Tomorrow, slot, null, [.. installerIds]))).Id;

    private async Task<AppointmentDto> OnCalendarAsync(int id) =>
        (await _sut.GetCalendarAsync(Tomorrow.AddDays(-30), Tomorrow.AddDays(30))).Single(a => a.Id == id);

    private static RescheduleAppointmentRequest To(DateTime date, string? slot, string? rowVersion, params int[] installerIds) =>
        new(date, slot, [.. installerIds], rowVersion);

    [Fact]
    public async Task The_calendar_has_installations_and_repair_visits_by_day()
    {
        var visit = await VisitAsync(_mario.Id, Tomorrow.AddDays(2));
        var installation = await InstallationAsync(DaySlotCodes.Afternoon, _mario.Id, _luigi.Id);
        var lastDayWithATime = await VisitAsync(date: Tomorrow.AddDays(6).AddHours(15));
        await VisitAsync(date: Tomorrow.AddDays(7));

        var week = await _sut.GetCalendarAsync(Tomorrow, Tomorrow.AddDays(6));

        Assert.Equal([installation, visit, lastDayWithATime], week.Select(a => a.Id));
        Assert.Equal(
            ("Installation", _quote.Id, "12/3", "Mario Rossi", "Monza", "Afternoon"),
            (week[0].Type, week[0].JobId, week[0].Reference, week[0].ClientName, week[0].City, week[0].Slot));
        Assert.Equal(["Luigi", "Mario"], week[0].Installers.Select(i => i.Name));
        Assert.Equal(
            ("Repair", _repair.Id, $"#{_repair.Id}", "Mario Rossi", "Milano", null, "Ring twice"),
            (week[1].Type, week[1].JobId, week[1].Reference, week[1].ClientName, week[1].City, week[1].Slot, week[1].Notes));
        Assert.Equal(["Mario"], week[1].Installers.Select(i => i.Name));
    }

    [Fact]
    public async Task The_visit_of_a_repair_on_our_own_installation_is_where_that_is()
    {
        _repair.QuoteId = _quote.Id;
        await _db.SaveChangesAsync();

        Assert.Equal("Monza", (await OnCalendarAsync(await VisitAsync())).City);
    }

    [Theory]
    [InlineData(-1, "ends before it starts")]
    [InlineData(CalendarAppointments.MaxDays + 1, "at most 93 days")]
    public async Task The_window_is_bounded(int days, string message)
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.GetCalendarAsync(Tomorrow, Tomorrow.AddDays(days)));

        Assert.Contains(message, error.Message);
    }

    [Fact]
    public async Task A_visit_moves_to_another_day_and_person_keeping_its_notes()
    {
        var before = await OnCalendarAsync(await VisitAsync(_luigi.Id));

        var moved = await _sut.RescheduleAsync(before.Id, To(Tomorrow.AddDays(3), null, before.RowVersion, _mario.Id));

        Assert.Equal((Tomorrow.AddDays(3), "Ring twice"), (moved.Date, moved.Notes));
        Assert.Equal(["Mario"], moved.Installers.Select(i => i.Name));
        Assert.NotEqual(before.RowVersion, moved.RowVersion);
        Assert.Equal([before.Id, before.Id], _notifier.Changed.Select(a => a.Id)); // booked, then moved
        Assert.Equal(moved.RowVersion, _notifier.Changed[^1].RowVersion);

        Assert.Empty((await _sut.RescheduleAsync(before.Id, To(Tomorrow, null, moved.RowVersion))).Installers);
    }

    [Fact]
    public async Task An_installation_moves_under_its_own_rules()
    {
        var before = await OnCalendarAsync(await InstallationAsync(DaySlotCodes.Morning, _luigi.Id));

        var moved = await _sut.RescheduleAsync(before.Id, To(Tomorrow.AddDays(1), DaySlotCodes.FullDay, before.RowVersion, _luigi.Id, _mario.Id));

        Assert.Equal((Tomorrow.AddDays(1), DaySlotCodes.FullDay), (moved.Date, moved.Slot));
        Assert.Equal(["Luigi", "Mario"], moved.Installers.Select(i => i.Name));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.RescheduleAsync(before.Id, To(DateTime.UtcNow.Date.AddDays(-1), DaySlotCodes.Morning, moved.RowVersion)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.RescheduleAsync(before.Id, To(Tomorrow, null, moved.RowVersion)));
    }

    [Fact]
    public async Task What_someone_else_moved_first_is_not_moved_again()
    {
        var visit = await OnCalendarAsync(await VisitAsync());
        await _sut.RescheduleAsync(visit.Id, To(Tomorrow.AddDays(1), null, visit.RowVersion));

        await Assert.ThrowsAsync<ConflictException>(() => _sut.RescheduleAsync(visit.Id, To(Tomorrow.AddDays(2), null, visit.RowVersion)));

        Assert.Equal(Tomorrow.AddDays(1), (await OnCalendarAsync(visit.Id)).Date);
    }

    [Fact]
    public async Task A_visit_onto_someones_full_day_asks_first()
    {
        await InstallationAsync(DaySlotCodes.FullDay, _luigi.Id);
        var visit = await OnCalendarAsync(await VisitAsync(_luigi.Id, Tomorrow.AddDays(1)));
        var onto = To(Tomorrow, null, visit.RowVersion, _luigi.Id);

        await Assert.ThrowsAsync<ScheduleConflictException>(() => _sut.RescheduleAsync(visit.Id, onto));

        Assert.Equal(Tomorrow, (await _sut.RescheduleAsync(visit.Id, onto with { AcceptConflicts = true })).Date);
    }

    [Fact]
    public async Task A_visit_takes_no_time_band_and_one_person()
    {
        var visit = await OnCalendarAsync(await VisitAsync());

        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.RescheduleAsync(visit.Id, To(Tomorrow, DaySlotCodes.Morning, visit.RowVersion, _luigi.Id)));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.RescheduleAsync(visit.Id, To(Tomorrow, null, visit.RowVersion, _luigi.Id, _mario.Id)));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.RescheduleAsync(visit.Id + 1, To(Tomorrow, null, null)));
    }

    [Fact]
    public async Task Open_calendars_hear_of_visits_changed_and_removed_on_the_repair()
    {
        var first = await VisitAsync();
        var second = await VisitAsync();
        await _repairs.UpdateScheduleEntryAsync(_repair.Id, first, new SaveRepairScheduleEntryRequest(_luigi.Id, Tomorrow, null));
        Assert.Equal([first, second, first], _notifier.Changed.Select(a => a.Id));
        Assert.Equal(("Repair", "Luigi"), (_notifier.Changed[^1].Type, _notifier.Changed[^1].Installers.Single().Name));

        await _repairs.DeleteScheduleEntryAsync(_repair.Id, first);
        Assert.Equal([first], _notifier.Deleted);

        await _repairs.DeleteAsync(_repair.Id);
        Assert.Equal([first, second], _notifier.Deleted);
    }
}
