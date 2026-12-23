using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Scheduling;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>Time reserved without a job: on the calendar with the rest, and in the way of the rest.</summary>
public class TimeBlockServiceTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly RecordingCalendarNotifier _notifier = new();
    private readonly TimeBlockService _sut;
    private readonly AppointmentService _calendar;
    private readonly Quote _quote;
    private readonly Repair _repair;
    private readonly Installer _luigi = new() { Name = "Luigi" };
    private readonly Installer _mario = new() { Name = "Mario" };

    private static DateTime Tomorrow => DateTime.UtcNow.Date.AddDays(1);

    public TimeBlockServiceTests()
    {
        TestDb.SeedDaySlots(_db);
        var client = TestDb.AddClient(_db);
        _quote = new Quote { ClientId = client.Id, Number = 12, CurrentStatus = QuoteStatusCodes.Confirmed };
        _repair = new Repair { ClientId = client.Id, Description = "Leak" };
        _db.AddRange(_luigi, _mario, _quote, _repair);
        _db.SaveChanges();
        _sut = new TimeBlockService(_db, new FakeCurrentUser("planner@example.com"), _notifier);
        _calendar = TestDb.CalendarOf(_db, _notifier);
    }

    private SaveTimeBlockRequest Course => new(" F-Gas course ", Tomorrow, DaySlotCodes.FullDay, [_mario.Id, _luigi.Id]);

    [Fact]
    public async Task Reserved_time_is_on_the_calendar_with_what_it_is_for_and_no_job()
    {
        var saved = await _sut.CreateAsync(Course with { HalfDays = 4 });

        var shown = Assert.Single(await _calendar.GetCalendarAsync(Tomorrow.AddDays(1), Tomorrow.AddDays(1))); // its second day
        Assert.Equal(
            (saved.Id, "Block", "F-Gas course", Store.DefaultId, 4), (shown.Id, shown.Type, shown.Notes, shown.StoreId, shown.HalfDays));
        Assert.Equal((null, null, null, null), (shown.JobId, shown.Reference, shown.ClientName, shown.City));
        Assert.Equal(["Luigi", "Mario"], shown.Installers.Select(i => i.Name));
        Assert.Equal([saved.Id], _notifier.Changed.Select(a => a.Id));
        Assert.Equal("planner@example.com", _db.TimeBlocks.Single().UpdatedBy);
    }

    [Fact]
    public async Task It_needs_a_purpose_someone_and_a_time_band()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateAsync(Course with { Notes = "  " }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateAsync(Course with { Notes = new string('x', TimeBlock.NotesMaxLength + 1) }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateAsync(Course with { InstallerIds = [] }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateAsync(Course with { Slot = null! }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateAsync(Course with { Slot = "Midnight" }));

        var saved = await _sut.CreateAsync(Course);
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _calendar.RescheduleAsync(saved.Id, new RescheduleAppointmentRequest(Tomorrow, DaySlotCodes.Morning, [], saved.RowVersion)));
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _calendar.RescheduleAsync(saved.Id, new RescheduleAppointmentRequest(Tomorrow, null, [_luigi.Id], saved.RowVersion)));
        Assert.Empty(_db.TimeBlocks.Where(b => b.Notes == ""));
    }

    [Fact]
    public async Task A_job_at_that_time_asks_first_and_says_what_the_time_is_for()
    {
        await _sut.CreateAsync(Course with { Slot = DaySlotCodes.Morning });
        var visit = new ScheduleJobRequest("Repair", _repair.Id, Tomorrow, DaySlotCodes.Morning, [_luigi.Id]);

        var refused = await Assert.ThrowsAsync<ScheduleConflictException>(() => _calendar.ScheduleAsync(visit));

        var conflict = Assert.Single(refused.Conflicts);
        Assert.Equal(("Luigi", "Block", "F-Gas course", null, null),
            (conflict.InstallerName, conflict.Kind, conflict.Reference, conflict.ClientName, conflict.OtherStoreName));
        Assert.Equal("Repair", (await _calendar.ScheduleAsync(visit with { Slot = DaySlotCodes.Afternoon })).Type);
    }

    [Fact]
    public async Task Reserving_time_that_is_taken_asks_first()
    {
        await _calendar.ScheduleAsync(new ScheduleJobRequest("Installation", _quote.Id, Tomorrow, DaySlotCodes.Afternoon, [_mario.Id]));

        var refused = await Assert.ThrowsAsync<ScheduleConflictException>(() => _sut.CreateAsync(Course));
        Assert.Equal(["12/1"], refused.Conflicts.Select(c => c.Reference));

        Assert.NotEqual(0, (await _sut.CreateAsync(Course with { AcceptConflicts = true })).Id);
    }

    [Fact]
    public async Task It_is_changed_moved_and_given_back_and_open_calendars_hear_of_it()
    {
        var saved = await _sut.CreateAsync(Course with { HalfDays = 4 });

        var changed = await _sut.UpdateAsync(
            saved.Id, new SaveTimeBlockRequest("Van service", Tomorrow.AddDays(-3), DaySlotCodes.Afternoon, [_luigi.Id], 3, saved.RowVersion)); // already begun
        Assert.Equal(("Van service", Tomorrow.AddDays(-3), DaySlotCodes.Afternoon, 3), (changed.Notes, changed.Date, changed.Slot, changed.HalfDays));
        Assert.Equal(["Luigi"], changed.Installers.Select(i => i.Name));
        await Assert.ThrowsAsync<ConflictException>(() => _sut.UpdateAsync(saved.Id, Course with { RowVersion = saved.RowVersion }));

        var moved = await _calendar.RescheduleAsync(
            saved.Id, new RescheduleAppointmentRequest(Tomorrow, DaySlotCodes.Afternoon, [_mario.Id], changed.RowVersion));
        Assert.Equal(("Van service", 3, "Mario"), (moved.Notes, moved.HalfDays, moved.Installers.Single().Name));

        await _sut.DeleteAsync(saved.Id);
        Assert.Equal([saved.Id, saved.Id, saved.Id], _notifier.Changed.Select(a => a.Id));
        Assert.Equal([saved.Id], _notifier.Deleted);
        Assert.Empty(await _calendar.GetCalendarAsync(Tomorrow, Tomorrow));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DeleteAsync(saved.Id));
    }

    [Fact]
    public async Task A_job_is_not_edited_or_deleted_as_reserved_time()
    {
        var installation = await _calendar.ScheduleAsync(
            new ScheduleJobRequest("Installation", _quote.Id, Tomorrow, DaySlotCodes.Morning, [_luigi.Id]));

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.UpdateAsync(installation.Id, Course));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DeleteAsync(installation.Id));
    }

    [Fact]
    public async Task Another_store_sees_that_the_time_is_taken_not_what_for()
    {
        const string database = "blocks-of-two-stores";
        using var both = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, [1, 2]), database);
        TestDb.SeedDaySlots(both);
        both.Stores.AddRange(new Store { Id = 1, Name = "Main" }, new Store { Id = 2, Name = "Branch" });
        var shared = new Installer { Name = "Anna" };
        both.Installers.Add(shared);
        both.SaveChanges();
        var user = new FakeCurrentUser();
        // Several stores and none selected: nowhere to put it.
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            new TimeBlockService(both, user, _notifier).CreateAsync(Course with { InstallerIds = [shared.Id] }));

        using var main = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, 1), database);
        await new TimeBlockService(main, user, _notifier).CreateAsync(Course with { InstallerIds = [shared.Id] });
        using var branch = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, 2), database);
        var refused = await Assert.ThrowsAsync<ScheduleConflictException>(() =>
            new TimeBlockService(branch, user, _notifier).CreateAsync(Course with { InstallerIds = [shared.Id] }));

        Assert.Equal(("Block", null, "Main"), (refused.Conflicts[0].Kind, refused.Conflicts[0].Reference, refused.Conflicts[0].OtherStoreName));
        Assert.Empty(await TestDb.CalendarOf(branch).GetCalendarAsync(Tomorrow, Tomorrow));
    }
}
