using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Scheduling;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Scheduling;

/// <summary>Booking someone who is already booked: what clashes, what does not, and how a planner goes ahead anyway.</summary>
public class ScheduleConflictTests
{
    private const int OtherStore = 2;
    private readonly string _database = $"conflicts-{Guid.NewGuid():N}";
    private readonly AppDbContext _db;
    private readonly Client _client;
    private readonly Installer _luigi = new() { Name = "Luigi", Crew = 1 };
    private readonly Installer _mario = new() { Name = "Mario", Crew = 1 };
    private int _number = 100;

    private static DateTime Day => DateTime.UtcNow.Date.AddDays(7);

    public ScheduleConflictTests()
    {
        _db = TestDb.Create(databaseName: _database);
        TestDb.SeedDaySlots(_db);
        _client = TestDb.AddClient(_db);
        _db.Installers.AddRange(_luigi, _mario);
        _db.RepairStatuses.AddRange(
            new RepairStatus { Code = RepairStatusCodes.New, Label = "New" },
            new RepairStatus { Code = RepairStatusCodes.Closed, Label = "Closed", IsTerminal = true });
        _db.SaveChanges();
    }

    private static InstallationService Installations(AppDbContext db) => new(db, new FakeCurrentUser(), new RecordingCalendarNotifier());
    private static RepairService Repairs(AppDbContext db) => new(db, new FakeCurrentUser());

    private Task<ScheduledInstallationDto> InstallAsync(
        string slot, DateTime? day = null, bool accept = false, AppDbContext? db = null, int? halfDays = null, params Installer[] crew)
    {
        db ??= _db;
        var quote = new Quote { ClientId = _client.Id, Number = _number++, CurrentStatus = QuoteStatusCodes.Confirmed };
        db.Quotes.Add(quote);
        db.SaveChanges();
        return Installations(db).CreateAsync(new UpsertScheduledInstallationRequest(
            quote.Id, day ?? Day, slot, null, crew.Select(i => i.Id).ToList(), AcceptConflicts: accept, HalfDays: halfDays));
    }

    private Repair AddRepair(string status = RepairStatusCodes.New)
    {
        var repair = new Repair { ClientId = _client.Id, Description = "Leak", Status = status };
        _db.Repairs.Add(repair);
        _db.SaveChanges();
        return repair;
    }

    private static async Task<IReadOnlyList<ScheduleConflictDto>> ConflictsAsync(Func<Task> booking) =>
        (await Assert.ThrowsAsync<ScheduleConflictException>(booking)).Conflicts;

    [Theory]
    [InlineData(DaySlotCodes.Morning, DaySlotCodes.Morning, true)]
    [InlineData(DaySlotCodes.Morning, DaySlotCodes.Afternoon, false)]
    [InlineData(DaySlotCodes.Morning, DaySlotCodes.FullDay, true)]
    [InlineData(DaySlotCodes.FullDay, DaySlotCodes.Afternoon, true)]
    public async Task Two_installations_clash_when_their_time_bands_overlap(string booked, string asked, bool clash)
    {
        await InstallAsync(booked, crew: _luigi);

        if (!clash)
        {
            await InstallAsync(asked, crew: _luigi);
            return;
        }

        var conflict = Assert.Single(await ConflictsAsync(() => InstallAsync(asked, crew: [_luigi, _mario])));
        Assert.Equal(
            new ScheduleConflictDto(_luigi.Id, "Luigi", "Installation", Day, booked, "100/1", _client.FullName, null), conflict);
        Assert.Single(_db.ScheduledInstallations);
    }

    [Fact]
    public async Task Another_day_another_person_or_nobody_never_clashes()
    {
        await InstallAsync(DaySlotCodes.FullDay, crew: _luigi);

        await InstallAsync(DaySlotCodes.FullDay, Day.AddDays(1), crew: _luigi);
        await InstallAsync(DaySlotCodes.FullDay, crew: _mario);
        await InstallAsync(DaySlotCodes.FullDay);
    }

    [Fact]
    public async Task The_planner_can_go_ahead_anyway()
    {
        await InstallAsync(DaySlotCodes.Morning, crew: _luigi);

        var second = await InstallAsync(DaySlotCodes.Morning, accept: true, crew: _luigi);

        Assert.Equal("Luigi", Assert.Single(second.Installers).Name);
    }

    [Fact]
    public async Task Moving_a_card_onto_a_booked_day_is_refused_until_accepted()
    {
        await InstallAsync(DaySlotCodes.Morning, crew: _luigi);
        var card = await InstallAsync(DaySlotCodes.Morning, Day.AddDays(1), crew: _luigi);
        var move = new RescheduleInstallationRequest(Day, DaySlotCodes.Morning, [_luigi.Id], card.RowVersion);

        await ConflictsAsync(() => Installations(TestDb.Create(databaseName: _database)).RescheduleAsync(card.Id, move));
        var moved = await Installations(TestDb.Create(databaseName: _database)).RescheduleAsync(card.Id, move with { AcceptConflicts = true });

        Assert.Equal(Day, moved.Date);
    }

    [Fact]
    public async Task An_edit_that_moves_nothing_asks_only_about_who_joins()
    {
        await InstallAsync(DaySlotCodes.Morning, crew: [_luigi, _mario]);
        var accepted = await InstallAsync(DaySlotCodes.Morning, accept: true, crew: _luigi);
        UpsertScheduledInstallationRequest Edit(params int[] crew) =>
            new(accepted.QuoteId, Day, DaySlotCodes.Morning, "Bring ladder", [.. crew]);

        // Luigi's double booking was accepted when it was made: changing the notes does not ask again.
        var edited = await Installations(TestDb.Create(databaseName: _database)).UpdateAsync(accepted.Id, Edit(_luigi.Id));
        Assert.Equal("Bring ladder", edited.Notes);

        var conflict = Assert.Single(await ConflictsAsync(
            () => Installations(TestDb.Create(databaseName: _database)).UpdateAsync(accepted.Id, Edit(_luigi.Id, _mario.Id))));
        Assert.Equal("Mario", conflict.InstallerName);
    }

    [Theory] // Luigi is away from the first afternoon to noon of the third day.
    [InlineData(0, DaySlotCodes.Morning, null, false)]
    [InlineData(0, DaySlotCodes.Afternoon, null, true)]
    [InlineData(1, DaySlotCodes.Morning, null, true)]
    [InlineData(2, DaySlotCodes.Morning, null, true)]
    [InlineData(2, DaySlotCodes.Afternoon, null, false)]
    [InlineData(3, DaySlotCodes.FullDay, null, false)]
    [InlineData(-1, DaySlotCodes.FullDay, 3, false)]
    [InlineData(-1, DaySlotCodes.FullDay, 4, true)]
    [InlineData(-5, DaySlotCodes.FullDay, 28, true)]
    public async Task A_longer_installation_takes_every_half_day_until_it_ends(int day, string slot, int? halfDays, bool clash)
    {
        await InstallAsync(DaySlotCodes.Afternoon, halfDays: 4, crew: _luigi);

        var booking = () => InstallAsync(slot, Day.AddDays(day), halfDays: halfDays, crew: _luigi);

        if (!clash)
        {
            await booking();
            return;
        }
        var conflict = Assert.Single(await ConflictsAsync(booking));
        Assert.Equal((Day, DaySlotCodes.Afternoon, 4), (conflict.Date, conflict.Slot, conflict.HalfDays));
    }

    [Fact]
    public async Task Making_an_installation_longer_asks_about_the_days_it_adds()
    {
        await InstallAsync(DaySlotCodes.Morning, Day.AddDays(1), crew: _luigi);
        var first = await InstallAsync(DaySlotCodes.FullDay, crew: _luigi);
        var longer = new UpsertScheduledInstallationRequest(first.QuoteId, Day, DaySlotCodes.FullDay, null, [_luigi.Id], HalfDays: 3);

        Assert.Equal(Day.AddDays(1), Assert.Single(await ConflictsAsync(() => Installations(_db).UpdateAsync(first.Id, longer))).Date);
        Assert.Equal(3, (await Installations(_db).UpdateAsync(first.Id, longer with { AcceptConflicts = true })).HalfDays);
    }

    [Fact]
    public async Task A_repair_visit_with_a_time_band_clashes_with_an_installation_then_but_not_with_other_visits()
    {
        var repair = AddRepair();
        await InstallAsync(DaySlotCodes.Morning, crew: _luigi);
        SaveRepairScheduleEntryRequest Visit(string slot) => new(_luigi.Id, Day, null, Slot: slot);

        var visit = await Repairs(_db).AddScheduleEntryAsync(repair.Id, Visit(DaySlotCodes.Afternoon));
        await Repairs(_db).AddScheduleEntryAsync(repair.Id, Visit(DaySlotCodes.Afternoon));
        Assert.Equal("100/1", Assert.Single(await ConflictsAsync(() => Repairs(_db).AddScheduleEntryAsync(repair.Id, Visit(DaySlotCodes.Morning)))).Reference);

        // Only its time changes, which asks as well.
        await ConflictsAsync(() => Repairs(_db).UpdateScheduleEntryAsync(repair.Id, visit.Id, Visit(DaySlotCodes.Morning)));
        Assert.Equal(2, (await ConflictsAsync(() => InstallAsync(DaySlotCodes.Afternoon, crew: _luigi))).Count);
    }

    [Fact]
    public async Task A_repair_visit_clashes_with_a_full_day_only()
    {
        var repair = AddRepair();
        await InstallAsync(DaySlotCodes.FullDay, crew: _luigi);
        await InstallAsync(DaySlotCodes.Morning, crew: _mario);
        SaveRepairScheduleEntryRequest Visit(Installer? who) => new(who?.Id, Day.AddHours(9), null);

        await Repairs(_db).AddScheduleEntryAsync(repair.Id, Visit(_mario));
        await Repairs(_db).AddScheduleEntryAsync(repair.Id, Visit(_mario)); // several visits in a day are normal
        await Repairs(_db).AddScheduleEntryAsync(repair.Id, Visit(null));

        var conflict = Assert.Single(await ConflictsAsync(() => Repairs(_db).AddScheduleEntryAsync(repair.Id, Visit(_luigi))));
        Assert.Equal(("Installation", DaySlotCodes.FullDay), (conflict.Kind, conflict.Slot));
    }

    [Fact]
    public async Task A_full_day_installation_clashes_with_the_visits_of_repairs_still_open()
    {
        var open = AddRepair();
        var closed = AddRepair(RepairStatusCodes.Closed);
        await Repairs(_db).AddScheduleEntryAsync(open.Id, new SaveRepairScheduleEntryRequest(_luigi.Id, Day.AddHours(9), null));
        await Repairs(_db).AddScheduleEntryAsync(closed.Id, new SaveRepairScheduleEntryRequest(_mario.Id, Day, null));

        await InstallAsync(DaySlotCodes.Morning, crew: _luigi);
        var conflicts = await ConflictsAsync(() => InstallAsync(DaySlotCodes.FullDay, crew: [_luigi, _mario]));

        Assert.Equal(["Installation", "Repair"], conflicts.Select(c => c.Kind));
        Assert.Equal((_luigi.Id, $"#{open.Id}", null), (conflicts[1].InstallerId, conflicts[1].Reference, conflicts[1].Slot));
    }

    [Fact]
    public async Task A_booking_in_a_store_the_planner_does_not_see_counts_without_saying_whose_it_is()
    {
        _db.Stores.AddRange(
            new Store { Id = Store.DefaultId, Name = "Centre" }, new Store { Id = OtherStore, Name = "Harbour" });
        await _db.SaveChangesAsync();
        var there = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, OtherStore), _database);
        await InstallAsync(DaySlotCodes.Morning, db: there, crew: _luigi);

        var conflict = Assert.Single(await ConflictsAsync(() => InstallAsync(DaySlotCodes.Morning, crew: _luigi)));

        Assert.Equal(new ScheduleConflictDto(_luigi.Id, "Luigi", "Installation", Day, DaySlotCodes.Morning, null, null, "Harbour"), conflict);
    }

    [Fact]
    public async Task A_visit_can_be_changed_and_removed()
    {
        var repair = AddRepair();
        await InstallAsync(DaySlotCodes.FullDay, crew: _luigi);
        var visit = await Repairs(_db).AddScheduleEntryAsync(repair.Id, new SaveRepairScheduleEntryRequest(_mario.Id, Day, "AM"));

        var moved = await Repairs(_db).UpdateScheduleEntryAsync(
            repair.Id, visit.Id, new SaveRepairScheduleEntryRequest(_mario.Id, Day.AddDays(1), "PM"));
        Assert.Equal((visit.Id, "Mario", Day.AddDays(1), "PM"), (moved.Id, moved.InstallerName, moved.Date, moved.Notes));

        // Handing it to someone taken that whole day asks; the same edit once accepted, or a later change of its notes, does not.
        var toLuigi = new SaveRepairScheduleEntryRequest(_luigi.Id, Day, "PM");
        await ConflictsAsync(() => Repairs(_db).UpdateScheduleEntryAsync(repair.Id, visit.Id, toLuigi));
        await Repairs(_db).UpdateScheduleEntryAsync(repair.Id, visit.Id, toLuigi with { AcceptConflicts = true });
        await Repairs(_db).UpdateScheduleEntryAsync(repair.Id, visit.Id, toLuigi with { Notes = "Bring gas" });

        await Repairs(_db).DeleteScheduleEntryAsync(repair.Id, visit.Id);
        Assert.Empty((await Repairs(_db).GetByIdAsync(repair.Id)).ScheduleEntries);
    }

    [Fact]
    public async Task A_visit_is_reached_only_through_its_own_repair_and_store()
    {
        var repair = AddRepair();
        var another = AddRepair();
        var visit = await Repairs(_db).AddScheduleEntryAsync(repair.Id, new SaveRepairScheduleEntryRequest(null, Day, null));
        var elsewhere = Repairs(TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, OtherStore), _database));

        await Assert.ThrowsAsync<NotFoundException>(() => Repairs(_db).DeleteScheduleEntryAsync(another.Id, visit.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => elsewhere.DeleteScheduleEntryAsync(repair.Id, visit.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => elsewhere.UpdateScheduleEntryAsync(
            repair.Id, visit.Id, new SaveRepairScheduleEntryRequest(null, Day, null)));
    }
}
