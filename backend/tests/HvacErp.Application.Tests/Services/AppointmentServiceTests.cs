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
        _sut = TestDb.CalendarOf(_db, _notifier);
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
    public async Task A_longer_installation_is_on_every_calendar_it_reaches_and_keeps_its_length_when_moved()
    {
        // From tomorrow afternoon, three half-days: until the evening of the day after.
        var planned = await _sut.ScheduleAsync(
            new ScheduleJobRequest("Installation", _quote.Id, Tomorrow, DaySlotCodes.Afternoon, [_luigi.Id], HalfDays: 3));
        Assert.Equal((Tomorrow, DaySlotCodes.Afternoon, 3), (planned.Date, planned.Slot, planned.HalfDays));
        Assert.Single(await _sut.GetCalendarAsync(Tomorrow.AddDays(1), Tomorrow.AddDays(5)));
        Assert.Empty(await _sut.GetCalendarAsync(Tomorrow.AddDays(2), Tomorrow.AddDays(5)));

        // Begun in the morning it takes that whole day, and is over at noon two days later.
        var moved = await _sut.RescheduleAsync(planned.Id, To(Tomorrow.AddDays(7), DaySlotCodes.Morning, planned.RowVersion, _luigi.Id));
        Assert.Equal((Tomorrow.AddDays(7), DaySlotCodes.FullDay, 3), (moved.Date, moved.Slot, moved.HalfDays));

        // Its own form sets the length: without one, it is over with its time band.
        var shorter = await _installations.UpdateAsync(
            planned.Id, new UpsertScheduledInstallationRequest(_quote.Id, Tomorrow, DaySlotCodes.Morning, null, [_luigi.Id]));
        Assert.Equal((DaySlotCodes.Morning, null), (shorter.Slot, shorter.HalfDays));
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
    public async Task A_visit_takes_a_time_band_or_none_and_one_person()
    {
        var visit = await OnCalendarAsync(await VisitAsync());

        var morning = await _sut.RescheduleAsync(visit.Id, To(Tomorrow, DaySlotCodes.Morning, visit.RowVersion, _luigi.Id));
        Assert.Equal(DaySlotCodes.Morning, morning.Slot);
        Assert.Equal(DaySlotCodes.Morning, Assert.Single((await _repairs.GetByIdAsync(_repair.Id)).ScheduleEntries).Slot);
        visit = await _sut.RescheduleAsync(visit.Id, To(Tomorrow, null, morning.RowVersion, _luigi.Id));
        Assert.Null(visit.Slot);

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.RescheduleAsync(visit.Id, To(Tomorrow, "Midnight", visit.RowVersion)));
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

    private async Task<IReadOnlyList<UnscheduledJobDto>> ToPlanAsync(UnscheduledJobQuery? query = null) =>
        (await _sut.ListUnscheduledAsync(query ?? new UnscheduledJobQuery())).Items;

    [Fact]
    public async Task The_jobs_to_plan_are_confirmed_quotes_and_open_repairs_with_nothing_booked()
    {
        var waiting = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);
        _quote.StatusEvents.Add(new QuoteStatusEvent { Status = QuoteStatusCodes.Confirmed, OccurredAt = waiting });
        _repair.InsertedAt = waiting.AddDays(-1);
        _db.AddRange(
            new RepairStatus { Code = RepairStatusCodes.New, Label = "New" },
            new RepairStatus { Code = RepairStatusCodes.Closed, Label = "Closed", IsTerminal = true });
        var client = _quote.ClientId;
        _db.AddRange(
            new Quote { ClientId = client, Number = 13, CurrentStatus = QuoteStatusCodes.SurveyDone },
            new Repair { ClientId = client, Description = "Done", Status = RepairStatusCodes.Closed },
            new Repair { ClientId = client, Description = "To be paid", Status = RepairStatusCodes.AwaitingPayment },
            new Repair { ClientId = client, Description = "No heating", Urgent = true, InsertedAt = waiting.AddDays(9) });
        await _db.SaveChangesAsync();

        var jobs = await ToPlanAsync();

        // Urgent first, then by how long they have waited.
        Assert.Equal(["No heating", "Leak", null], jobs.Select(j => j.Description));
        Assert.Equal(
            ("Installation", _quote.Id, "12/3", "Mario Rossi", "Monza", false, waiting),
            (jobs[2].Type, jobs[2].JobId, jobs[2].Reference, jobs[2].ClientName, jobs[2].City, jobs[2].Urgent, jobs[2].Since));
        Assert.Equal(("Repair", _repair.Id, $"#{_repair.Id}", "Milano"), (jobs[1].Type, jobs[1].JobId, jobs[1].Reference, jobs[1].City));

        var installation = await InstallationAsync();
        await VisitAsync();
        Assert.Equal(["No heating"], (await ToPlanAsync()).Select(j => j.Description));

        await _installations.DeleteAsync(installation);
        Assert.Contains(await ToPlanAsync(), j => j.Reference == "12/3");
    }

    [Theory]
    [InlineData(null, "monza", new[] { "Installation" })]
    [InlineData(null, "12", new[] { "Installation" })]
    [InlineData(null, "rossi", new[] { "Installation", "Repair" })]
    [InlineData("Repair", null, new[] { "Repair" })]
    [InlineData("Installation", "milano", new string[0])]
    public async Task The_jobs_to_plan_are_searched_and_filtered(string? type, string? search, string[] expected)
    {
        var jobs = await ToPlanAsync(new UnscheduledJobQuery { Type = type, Search = search, Sort = "city:desc" });

        Assert.Equal(expected, jobs.Select(j => j.Type));
    }

    [Theory]
    [InlineData("city", new[] { "Como, urgent", "Como, first", "Como, last", "Lecco", "Nowhere" })]
    [InlineData("city:desc", new[] { "Lecco", "Como, urgent", "Como, first", "Como, last", "Nowhere" })]
    public async Task The_jobs_to_plan_go_city_by_city_the_most_pressing_first(string sort, string[] expected)
    {
        var since = new DateTime(2026, 3, 2, 9, 0, 0, DateTimeKind.Utc);
        Repair In(string? city, string description, int day, bool urgent = false) => new()
        {
            Client = new Client { FullName = description, Code = description, City = city },
            Description = description, InsertedAt = since.AddDays(day), Urgent = urgent,
        };
        _db.AddRange(
            In(" ", "Nowhere", 0), In("Como", "Como, last", 3), In("Lecco", "Lecco", 1), In("como ", "Como, first", 2),
            In("COMO", "Como, urgent", 4, urgent: true));
        await _db.SaveChangesAsync();

        var jobs = await ToPlanAsync(new UnscheduledJobQuery { Type = "Repair", Sort = sort });

        Assert.Equal(expected, jobs.Where(j => j.JobId != _repair.Id).Select(j => j.Description));
    }

    [Fact]
    public async Task A_repair_to_plan_is_found_by_the_number_people_use()
    {
        Assert.Equal([_repair.Id], (await ToPlanAsync(new UnscheduledJobQuery { Search = $"#{_repair.Id}", Type = "Repair" })).Select(j => j.JobId));
        await Assert.ThrowsAsync<BusinessRuleException>(() => ToPlanAsync(new UnscheduledJobQuery { Type = "Block" }));
    }

    [Fact]
    public async Task A_quote_is_planned_from_the_calendar_once()
    {
        var plan = new ScheduleJobRequest("Installation", _quote.Id, Tomorrow, DaySlotCodes.Morning, [_luigi.Id, _mario.Id], "Bring the ladder");
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ScheduleAsync(plan with { Slot = null }));

        var planned = await _sut.ScheduleAsync(plan);

        Assert.Equal(("Installation", "12/3", Tomorrow, "Morning", "Bring the ladder"), (planned.Type, planned.Reference, planned.Date, planned.Slot, planned.Notes));
        Assert.Equal(["Luigi", "Mario"], planned.Installers.Select(i => i.Name));
        Assert.Equal([planned.Id], _notifier.Changed.Select(a => a.Id));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ScheduleAsync(plan with { AcceptConflicts = true }));

        // Work with a break in between is one more installation of the quote, for whoever says so.
        var again = new UpsertScheduledInstallationRequest(_quote.Id, Tomorrow.AddDays(5), DaySlotCodes.FullDay, null, [_luigi.Id]);
        await Assert.ThrowsAsync<BusinessRuleException>(() => _installations.CreateAsync(again));
        var second = await _installations.CreateAsync(again with { Another = true });

        var both = await _installations.ListAsync(new InstallationListQuery { QuoteId = _quote.Id, Sort = "date:asc" });
        Assert.Equal([planned.Id, second.Id], both.Items.Select(i => i.Id));
        await _installations.DeleteAsync(planned.Id);
        Assert.DoesNotContain(await ToPlanAsync(), j => j.Type == "Installation"); // the other one is still booked
    }

    [Fact]
    public async Task A_visit_is_planned_from_the_calendar_under_the_rules_of_a_visit()
    {
        await InstallationAsync(DaySlotCodes.FullDay, _luigi.Id);
        var plan = new ScheduleJobRequest("Repair", _repair.Id, Tomorrow, null, [_luigi.Id]);

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ScheduleAsync(plan with { Slot = DaySlotCodes.Morning, HalfDays = 3 }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ScheduleAsync(plan with { InstallerIds = [_luigi.Id, _mario.Id] }));
        await Assert.ThrowsAsync<ScheduleConflictException>(() => _sut.ScheduleAsync(plan));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.ScheduleAsync(plan with { JobId = 987654 }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ScheduleAsync(plan with { Type = "Block" }));

        var planned = await _sut.ScheduleAsync(plan with { AcceptConflicts = true });

        Assert.Equal(("Repair", _repair.Id, null, "Luigi"), (planned.Type, planned.JobId, planned.Slot, planned.Installers.Single().Name));
    }
}
