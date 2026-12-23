using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Scheduling;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>Holidays, closures and leave: entered once, on the calendar, and in the way of whoever plans on them.</summary>
public class DayOffServiceTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly DayOffService _sut;
    private readonly AppointmentService _calendar;
    private readonly Quote _quote;
    private readonly Repair _repair;
    private readonly Installer _luigi = new() { Name = "Luigi" };
    private readonly Installer _mario = new() { Name = "Mario" };

    private static DateTime Monday { get; } = NextMonday();

    public DayOffServiceTests()
    {
        TestDb.SeedDaySlots(_db);
        var client = TestDb.AddClient(_db);
        _quote = new Quote { ClientId = client.Id, Number = 12, CurrentStatus = QuoteStatusCodes.Confirmed };
        _repair = new Repair { ClientId = client.Id, Description = "Leak" };
        _db.AddRange(_luigi, _mario, _quote, _repair);
        _db.SaveChanges();
        _sut = new DayOffService(_db, new FakeCurrentUser("planner@example.com"));
        _calendar = TestDb.CalendarOf(_db);
    }

    private static DateTime NextMonday()
    {
        var day = DateTime.UtcNow.Date.AddDays(7);
        return day.AddDays((8 - (int)day.DayOfWeek) % 7);
    }

    private static DateTime Day(int year, int month, int day) => new(year, month, day, 0, 0, 0, DateTimeKind.Utc);

    private ScheduleJobRequest Install(DateTime day, string slot = DaySlotCodes.FullDay, int? halfDays = null, bool accept = false, params Installer[] crew) =>
        new(AppointmentTypeCodes.Installation, _quote.Id, day, slot, crew.Select(i => i.Id).ToList(), AcceptConflicts: accept, HalfDays: halfDays);

    private ScheduleJobRequest Visit(DateTime day, string? slot, params Installer[] who) =>
        new(AppointmentTypeCodes.Repair, _repair.Id, day, slot, who.Select(i => i.Id).ToList());

    private static async Task<IReadOnlyList<ScheduleConflictDto>> ConflictsAsync(Func<Task> planning) =>
        (await Assert.ThrowsAsync<ScheduleConflictException>(planning)).Conflicts;

    [Fact]
    public async Task A_holiday_of_every_year_is_on_the_calendar_of_each_year_from_its_first()
    {
        await _sut.CreateAsync(new SaveDayOffRequest(null, " New Year ", Day(2026, 12, 31), Day(2027, 1, 1), EveryYear: true));

        Assert.Empty(await _sut.GetCalendarAsync(Day(2025, 12, 1), Day(2026, 1, 31)));
        // The one that began the year before reaches into this window.
        var shown = await _sut.GetCalendarAsync(Day(2028, 1, 1), Day(2028, 3, 1));
        Assert.Equal((Day(2027, 12, 31), Day(2028, 1, 1), "New Year"), (Assert.Single(shown).FirstDay, shown[0].LastDay, shown[0].Name));
        Assert.Equal(Day(2028, 12, 31), Assert.Single(await _sut.GetCalendarAsync(Day(2028, 12, 1), Day(2028, 12, 31))).FirstDay);
    }

    [Fact]
    public async Task A_holiday_on_29_February_is_on_the_28th_when_there_is_none()
    {
        await _sut.CreateAsync(new SaveDayOffRequest(null, "Leap day", Day(2028, 2, 29), EveryYear: true));

        Assert.Equal(Day(2029, 2, 28), Assert.Single(await _sut.GetCalendarAsync(Day(2029, 2, 1), Day(2029, 3, 31))).FirstDay);
        Assert.Equal(Day(2032, 2, 29), Assert.Single(await _sut.GetCalendarAsync(Day(2032, 2, 1), Day(2032, 3, 31))).FirstDay);
    }

    [Fact]
    public async Task The_calendar_has_the_closures_of_a_day_before_who_is_away()
    {
        await _sut.CreateAsync(new SaveDayOffRequest(_luigi.Id, null, Monday.AddDays(-10), Monday.AddDays(3)));
        await _sut.CreateAsync(new SaveDayOffRequest(_mario.Id, null, Monday, Slot: DaySlotCodes.Morning));
        await _sut.CreateAsync(new SaveDayOffRequest(null, "Stocktaking", Monday));
        await _sut.CreateAsync(new SaveDayOffRequest(null, "Next week", Monday.AddDays(7)));

        var shown = await _sut.GetCalendarAsync(Monday, Monday.AddDays(6));

        Assert.Equal(["Luigi", "Stocktaking", "Mario"], shown.Select(d => d.InstallerName ?? d.Name));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.GetCalendarAsync(Monday, Monday.AddDays(100)));
    }

    [Fact]
    public async Task Planning_on_a_closed_day_asks_first_whoever_goes()
    {
        await _sut.CreateAsync(new SaveDayOffRequest(null, "Stocktaking", Monday.AddDays(1)));

        var conflict = Assert.Single(await ConflictsAsync(() => _calendar.ScheduleAsync(Install(Monday, halfDays: 4))));
        Assert.Equal(
            (null, null, ScheduleConflicts.HolidayKind, "Stocktaking", Monday.AddDays(1), DaySlotCodes.FullDay, null),
            (conflict.InstallerId, conflict.InstallerName, conflict.Kind, conflict.Reference, conflict.Date, conflict.Slot, conflict.HalfDays));
        await ConflictsAsync(() => _calendar.ScheduleAsync(Visit(Monday.AddDays(1), null)));

        _db.ChangeTracker.Clear();
        var planned = await _calendar.ScheduleAsync(Install(Monday, halfDays: 4, accept: true));

        // Agreed once: who goes may change without being asked about the day again.
        var crewed = await _calendar.RescheduleAsync(planned.Id, new RescheduleAppointmentRequest(Monday, DaySlotCodes.FullDay, [_luigi.Id], planned.RowVersion));
        Assert.Equal("Luigi", Assert.Single(crewed.Installers).Name);
    }

    [Theory]
    [InlineData(DaySlotCodes.Morning, true)]
    [InlineData(DaySlotCodes.Afternoon, false)]
    [InlineData(DaySlotCodes.FullDay, true)]
    [InlineData(null, false)]
    public async Task Half_a_day_off_leaves_the_other_half(string? slot, bool clash)
    {
        await _sut.CreateAsync(new SaveDayOffRequest(_luigi.Id, null, Monday, Slot: DaySlotCodes.Morning));

        // A visit without a time band fits around it, as around half a day of work.
        Task<AppointmentDto> Plan() => slot is DaySlotCodes.FullDay ? _calendar.ScheduleAsync(Install(Monday, crew: _luigi)) : _calendar.ScheduleAsync(Visit(Monday, slot, _luigi));
        if (!clash)
        {
            await Plan();
            return;
        }

        var conflict = Assert.Single(await ConflictsAsync(Plan));
        Assert.Equal((_luigi.Id, "Luigi", ScheduleConflicts.LeaveKind, null), (conflict.InstallerId, conflict.InstallerName, conflict.Kind, conflict.Reference));
    }

    [Fact]
    public async Task Leave_is_in_the_way_of_that_person_only_and_named_with_a_double_booking()
    {
        await _sut.CreateAsync(new SaveDayOffRequest(_luigi.Id, null, Monday.AddDays(-2), Monday.AddDays(2)));
        await _calendar.ScheduleAsync(Visit(Monday, DaySlotCodes.Morning, _mario));

        Assert.Equal(
            [("Luigi", ScheduleConflicts.LeaveKind, 10), ("Mario", AppointmentTypeCodes.Repair, null)],
            (await ConflictsAsync(() => _calendar.ScheduleAsync(Install(Monday, crew: [_mario, _luigi])))).Select(c => (c.InstallerName, c.Kind, c.HalfDays)));

        _db.ChangeTracker.Clear();
        await _calendar.ScheduleAsync(Install(Monday, DaySlotCodes.Afternoon, crew: _mario));
    }

    [Fact]
    public async Task Someone_booked_can_go_on_leave_only_when_the_planner_accepts_it()
    {
        await _calendar.ScheduleAsync(Install(Monday, crew: _luigi));
        var leave = new SaveDayOffRequest(_luigi.Id, null, Monday.AddDays(-20), Monday.AddDays(20));

        Assert.Equal("12/1", Assert.Single(await ConflictsAsync(() => _sut.CreateAsync(leave))).Reference);

        _db.ChangeTracker.Clear();
        var saved = await _sut.CreateAsync(leave with { AcceptConflicts = true });
        // The same days for the same person again: nothing to ask.
        await _sut.UpdateAsync(saved.Id, leave);
        await ConflictsAsync(() => _sut.UpdateAsync(saved.Id, leave with { LastDay = Monday.AddDays(1) }));

        _db.ChangeTracker.Clear();
        await _sut.CreateAsync(new SaveDayOffRequest(null, "Closed", Monday)); // the jobs of that day stay where they are
    }

    [Fact]
    public async Task The_list_has_what_is_not_over_and_every_holiday_that_comes_back()
    {
        await _sut.CreateAsync(new SaveDayOffRequest(null, "Christmas", Day(2020, 12, 25), EveryYear: true));
        await _sut.CreateAsync(new SaveDayOffRequest(null, "Moving house", Monday.AddDays(-30)));
        await _sut.CreateAsync(new SaveDayOffRequest(_luigi.Id, null, Monday.AddDays(-3), Monday));
        await _sut.CreateAsync(new SaveDayOffRequest(_mario.Id, null, Monday.AddDays(9)));

        async Task<string[]> Names(DayOffQuery query) => (await _sut.ListAsync(query)).Items.Select(d => d.InstallerName ?? d.Name!).ToArray();

        Assert.Equal(["Christmas", "Luigi", "Mario"], await Names(new DayOffQuery { From = Monday }));
        Assert.Equal(["Mario", "Luigi", "Moving house", "Christmas"], await Names(new DayOffQuery { Sort = "lastDay:desc" }));
        Assert.Equal(["Luigi"], await Names(new DayOffQuery { Search = "LUI" }));
        Assert.Equal(["Christmas"], await Names(new DayOffQuery { Search = "christ" }));
        Assert.Equal(["Mario"], await Names(new DayOffQuery { InstallerId = _mario.Id }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ListAsync(new DayOffQuery { Sort = "name" }));
    }

    [Fact]
    public async Task What_makes_no_sense_is_refused()
    {
        var retired = new Installer { Name = "Retired", Active = false };
        _db.Installers.Add(retired);
        await _db.SaveChangesAsync();
        var closed = new SaveDayOffRequest(null, "Closed", Monday);
        var leave = new SaveDayOffRequest(_luigi.Id, null, Monday);

        foreach (var request in new[]
        {
            closed with { Name = " " },
            closed with { Name = new string('x', DayOff.NameMaxLength + 1) },
            closed with { FirstDay = default },
            closed with { LastDay = Monday.AddDays(-1) },
            closed with { LastDay = Monday.AddDays(DayOff.MaxDays) },
            closed with { Slot = DaySlotCodes.FullDay },
            closed with { Slot = DaySlotCodes.Morning, LastDay = Monday.AddDays(1) },
            leave with { Name = "Flu" },
            leave with { EveryYear = true },
            leave with { InstallerId = retired.Id },
        })
        {
            await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateAsync(request));
            _db.ChangeTracker.Clear();
        }

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.CreateAsync(leave with { InstallerId = 999 }));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DeleteAsync(999));
    }

    [Fact]
    public async Task A_removed_day_off_can_be_planned_on_again()
    {
        var closed = await _sut.CreateAsync(new SaveDayOffRequest(null, "Closed", Monday));

        await _sut.DeleteAsync(closed.Id);

        await _calendar.ScheduleAsync(Install(Monday));
    }
}
