using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Scheduling;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Seed;
using HvacErp.Infrastructure.Tenancy;

namespace HvacErp.Application.Tests.Scheduling;

/// <summary>
/// Planners booking the same person at the same moment, on a real Postgres (the in-memory provider has no
/// locks). Runs only when <c>POSTGRES_TEST_CONNECTION</c> is set.
/// </summary>
public class ScheduleConflictPostgresTests : IAsyncLifetime
{
    private const int Planners = 6;
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");
    private readonly string _database = $"hvac_erp_conflicts_{Guid.NewGuid():N}";

    private AppDbContext Open(ITenantContext? tenant = null) => new(
        new DbContextOptionsBuilder<AppDbContext>().UseNpgsql($"{Server};Database={_database};Pooling=false").UseSnakeCaseNamingConvention().Options,
        tenant ?? TestDb.DefaultTenant);

    public async Task InitializeAsync()
    {
        if (Server is null) return;
        await using var db = Open();
        await db.Database.MigrateAsync();
        await DevDataSeeder.SeedAsync(db);
    }

    public async Task DisposeAsync()
    {
        if (Server is null) return;
        await using var db = Open();
        await db.Database.EnsureDeletedAsync();
    }

    [Fact]
    public async Task The_jobs_to_plan_come_with_how_long_each_installation_takes()
    {
        if (Server is null) return;

        await using var db = Open();
        var client = new Client { Code = "E1", FullName = "Client" };
        var unit = new Product { Brand = "Acme", Model = "A1", PriceListId = await db.ProductPriceLists.Select(p => p.Id).FirstAsync() };
        var wiring = await db.ExtraTypes.SingleAsync(e => e.Code == "ELECTRICAL_WIRING");
        wiring.InstallationHours = 0.5m;
        Quote Confirmed(int number) => new() { Client = client, Number = number, CurrentStatus = QuoteStatusCodes.Confirmed };
        var whole = Confirmed(901);
        whole.Products.Add(new QuoteProduct { Product = unit, Role = ProductRole.ExternalUnit, Quantity = 1 });
        whole.Products.Add(new QuoteProduct { Product = unit, Role = ProductRole.InternalUnit, Quantity = 2 });
        whole.DuctedUnits.Add(new DuctedUnit { Outlets = [new DuctedUnitOutlet { Position = 1, VentCount = 3 }, new DuctedUnitOutlet { Position = 2, VentCount = 1 }] });
        whole.Extras.Add(new QuoteExtra { ExtraTypeId = wiring.Id, Quantity = 3 });
        db.AddRange(whole, Confirmed(902)); // the second has nothing on it
        await db.SaveChangesAsync();
        await new InstallationTimesService(db, new FakeCurrentUser()).UpdateAsync(new InstallationTimesDto(2, 3, null, 1, 8));

        // 2 + 2×3 + 4×1 + 3×0.5 = 13.5 hours.
        var jobs = await TestDb.CalendarOf(db).ListUnscheduledAsync(new UnscheduledJobQuery { Sort = "since" });
        Assert.Equal([("901/1", 4), ("902/1", (int?)null)], jobs.Items.Select(j => (j.Reference, j.EstimatedHalfDays)).Order());
    }

    [Fact]
    public async Task The_days_an_appointment_takes_are_the_same_in_the_database_as_here()
    {
        if (Server is null) return;

        var monday = new DateTime(2026, 3, 23, 0, 0, 0, DateTimeKind.Utc); // summer time begins that Sunday
        await using var db = Open();
        // A session elsewhere must not move a day.
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("SET TIME ZONE 'Europe/Rome'");
        var client = new Client { Code = "C1", FullName = "Client" };
        var quote = new Quote { Client = client, Number = 1, CurrentStatus = QuoteStatusCodes.Confirmed };
        db.Add(quote);
        await db.SaveChangesAsync();
        var plans = (from slot in new[] { DaySlotCodes.Morning, DaySlotCodes.Afternoon, DaySlotCodes.FullDay }
                     from length in new int?[] { null, 2, 3, 4, 11, 12, 13, 28 }
                     select PlannedTime.Of(monday, slot, length)).Distinct().ToList();
        db.AddRange(plans.Select(p => new ScheduledInstallation { QuoteId = quote.Id, Date = p.Date, Slot = p.Slot, HalfDays = p.HalfDays }));
        await db.SaveChangesAsync();

        for (var day = -1; day <= PlannedTime.MaxDays + 1; day++)
        {
            var from = monday.AddDays(day);
            var found = await db.Appointments.TakingDays(from, from.AddDays(1)).Select(a => new { a.Slot, a.HalfDays }).ToListAsync();

            Assert.Equal(
                plans.Where(p => p.Days().Any(d => d.Day == from)).Select(p => $"{p.Slot} {p.HalfDays}").Order(),
                found.Select(a => $"{a.Slot} {a.HalfDays}").Order());
        }
    }

    [Fact]
    public async Task An_installers_feed_is_read_by_the_database_whatever_the_tenant()
    {
        if (Server is null) return;

        string key;
        await using (var db = Open())
        {
            var client = new Client { Code = "C1", FullName = "Client", Address = "Via Roma 1", City = "Milano" };
            var quote = new Quote { Client = client, Number = 7, CurrentStatus = QuoteStatusCodes.Confirmed, InstallationCity = "Como" };
            var (anna, repair) = (new Installer { Name = "Anna" }, new Repair { Client = client });
            db.AddRange(quote, anna, new Installer { Name = "Zeno" }, repair);
            await db.SaveChangesAsync();
            var today = DateTime.UtcNow.Date;
            AppointmentInstaller[] Anna() => [new() { InstallerId = anna.Id }];
            db.AddRange(
                new ScheduledInstallation { QuoteId = quote.Id, Date = today, HalfDays = 3, Slot = DaySlotCodes.Afternoon, Installers = Anna() },
                new RepairScheduleEntry { RepairId = repair.Id, Date = today.AddDays(1), Installers = Anna() },
                new TimeBlock { Date = today.AddDays(2), Notes = "Van service", Installers = Anna() },
                new ScheduledInstallation { QuoteId = quote.Id, Date = today.AddDays(3) });
            await db.SaveChangesAsync();
            key = (await new CalendarFeedService(db, TimeProvider.System).CreateAsync(anna.Id)).Key;
        }

        await using var phone = Open(FixedTenantContext.None);
        var file = (await new CalendarFeedService(phone, TimeProvider.System).ReadAsync(key, null))!.Replace("\r\n ", "");
        Assert.Equal(3, file.Split("BEGIN:VEVENT").Length - 1);
        Assert.Contains("SUMMARY:Installation 7/1: Client (from the afternoon)\r\nLOCATION:Como\r\n", file);
        Assert.Contains(": Client\r\nLOCATION:Via Roma 1\\, Milano\r\n", file);
        Assert.Contains("SUMMARY:Reserved: Van service (morning)\r\n", file);
    }

    [Fact]
    public async Task Days_off_are_found_listed_and_kept_whole_by_the_database()
    {
        if (Server is null) return;

        var monday = new DateTime(2026, 3, 23, 0, 0, 0, DateTimeKind.Utc);
        await using var db = Open();
        await db.Database.OpenConnectionAsync();
        await db.Database.ExecuteSqlRawAsync("SET TIME ZONE 'Europe/Rome'");
        var (luigi, sut) = (new Installer { Name = "Luigi" }, new DayOffService(db, new FakeCurrentUser()));
        db.Add(luigi);
        await db.SaveChangesAsync();
        await sut.CreateAsync(new SaveDayOffRequest(null, "Spring day", monday.AddYears(-3), EveryYear: true));
        await sut.CreateAsync(new SaveDayOffRequest(luigi.Id, null, monday.AddDays(-5), monday.AddDays(-1)));
        await sut.CreateAsync(new SaveDayOffRequest(luigi.Id, null, monday, Slot: DaySlotCodes.Afternoon));

        Assert.Equal(["Spring day", "Luigi"], (await sut.GetCalendarAsync(monday, monday.AddDays(6))).Select(d => d.InstallerName ?? d.Name!));
        Assert.Equal(2, (await sut.ListAsync(new DayOffQuery { From = monday })).Total);
        Assert.Equal(2, (await sut.ListAsync(new DayOffQuery { Search = "LUIGI", InstallerId = luigi.Id, Sort = "lastDay:desc" })).Total);
        var refused = await Assert.ThrowsAsync<ScheduleConflictException>(() =>
            db.EnsureFreeAsync([luigi.Id], new PlannedTime(monday, DaySlotCodes.Afternoon, 2), visit: false, 0, newTime: true, CancellationToken.None));
        Assert.Equal([ScheduleConflicts.HolidayKind, ScheduleConflicts.LeaveKind], refused.Conflicts.Select(c => c.Kind));

        foreach (var nonsense in new[]
        {
            new DayOff { FirstDay = monday, LastDay = monday },
            new DayOff { FirstDay = monday, LastDay = monday.AddDays(-1), Name = "Backwards" },
            new DayOff { FirstDay = monday, LastDay = monday.AddDays(1), Name = "Two mornings", Slot = DaySlotCodes.Morning },
            new DayOff { FirstDay = monday, LastDay = monday, InstallerId = luigi.Id, Name = "Why" },
            new DayOff { FirstDay = monday, LastDay = monday, InstallerId = luigi.Id, EveryYear = true },
        })
        {
            db.Add(nonsense);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
            db.ChangeTracker.Clear();
        }

        await db.Installers.Where(i => i.Id == luigi.Id).ExecuteDeleteAsync(); // no record names him: his leave goes too
        Assert.Equal("Spring day", (await db.DaysOff.SingleAsync()).Name);
    }

    [Fact]
    public async Task A_type_of_a_later_release_is_left_out_not_an_error()
    {
        if (Server is null) return;

        await using var db = Open();
        var day = DateTime.UtcNow.Date.AddDays(7);
        var installer = new Installer { Name = "Luigi" };
        var client = new Client { Code = "C1", FullName = "Client" };
        var quote = new Quote { Client = client, Number = 1, CurrentStatus = QuoteStatusCodes.Confirmed };
        db.AddRange(installer, quote);
        await db.SaveChangesAsync();
        // The check constraint of today knows no more types than the model; the later release's would.
        await db.Database.ExecuteSqlRawAsync("ALTER TABLE appointments DROP CONSTRAINT ck_appointments_type");
        await db.Database.ExecuteSqlAsync($"""
            WITH later AS (
                INSERT INTO appointments (tenant_id, store_id, type, date, slot, notes, concurrency_token)
                VALUES ({quote.TenantId}, {quote.StoreId}, 'Later', {day}, 'Morning', 'Something new', gen_random_uuid()) RETURNING id)
            INSERT INTO appointment_installers (tenant_id, appointment_id, installer_id) SELECT {quote.TenantId}, id, {installer.Id} FROM later
            """);
        var installations = new InstallationService(db, new FakeCurrentUser(), new RecordingCalendarNotifier());

        var booked = await installations.CreateAsync(
            new UpsertScheduledInstallationRequest(quote.Id, day, DaySlotCodes.Morning, null, [installer.Id]));

        var calendar = TestDb.CalendarOf(db);
        Assert.Equal([booked.Id], (await calendar.GetCalendarAsync(day, day)).Select(a => a.Id));
    }

    [Fact]
    public async Task Reserved_time_is_read_moved_and_in_the_way_in_the_database()
    {
        if (Server is null) return;

        await using var db = Open();
        var day = DateTime.UtcNow.Date.AddDays(7);
        var installer = new Installer { Name = "Luigi" };
        var quote = new Quote { Client = new Client { Code = "C1", FullName = "Client" }, Number = 1, CurrentStatus = QuoteStatusCodes.Confirmed };
        db.AddRange(installer, quote);
        await db.SaveChangesAsync();
        var blocks = new TimeBlockService(db, new FakeCurrentUser(), new RecordingCalendarNotifier());

        var block = await blocks.CreateAsync(new SaveTimeBlockRequest("Van service", day, DaySlotCodes.FullDay, [installer.Id], HalfDays: 3));
        db.ChangeTracker.Clear();
        var moved = await TestDb.CalendarOf(db).RescheduleAsync(
            block.Id, new RescheduleAppointmentRequest(day.AddDays(1), DaySlotCodes.FullDay, [installer.Id], block.RowVersion));

        Assert.Equal(("Block", "Van service", day.AddDays(1), 3), (moved.Type, moved.Notes, moved.Date, moved.HalfDays));
        Assert.Equal([block.Id], (await TestDb.CalendarOf(db).GetCalendarAsync(day.AddDays(2), day.AddDays(2))).Select(a => a.Id));
        var refused = await Assert.ThrowsAsync<ScheduleConflictException>(() =>
            new InstallationService(db, new FakeCurrentUser(), new RecordingCalendarNotifier()).CreateAsync(
                new UpsertScheduledInstallationRequest(quote.Id, day.AddDays(2), DaySlotCodes.Morning, null, [installer.Id])));
        Assert.Equal(("Block", "Van service", null), (refused.Conflicts[0].Kind, refused.Conflicts[0].Reference, refused.Conflicts[0].ClientName));
    }

    [Fact]
    public async Task What_was_not_done_is_planned_again_in_the_database()
    {
        if (Server is null) return;

        await using var db = Open();
        var day = DateTime.UtcNow.Date;
        var installer = new Installer { Name = "Luigi" };
        var client = new Client { Code = "C1", FullName = "Client" };
        var quote = new Quote { Client = client, Number = 1, CurrentStatus = QuoteStatusCodes.Confirmed };
        var repair = new Repair { Client = client, Description = "Leak" };
        db.AddRange(installer, quote, repair);
        await db.SaveChangesAsync();
        var calendar = TestDb.CalendarOf(db);
        async Task<int> PlanAsync(string type, int job) =>
            (await calendar.ScheduleAsync(new ScheduleJobRequest(type, job, day, DaySlotCodes.Morning, [installer.Id]))).Id;

        await calendar.SetStatusAsync(
            await PlanAsync("Installation", quote.Id), new SetAppointmentStatusRequest(AppointmentStatusCodes.NotDone, "Rain"));

        // Free again that morning, and the quote is to plan again; then a visit is planned for that morning.
        Assert.Equal(["Installation", "Repair"], (await calendar.ListUnscheduledAsync(new UnscheduledJobQuery())).Items.Select(j => j.Type).Order());
        var visit = await PlanAsync("Repair", repair.Id);
        Assert.Equal(["Installation"], (await calendar.ListUnscheduledAsync(new UnscheduledJobQuery())).Items.Select(j => j.Type));
        await calendar.SetStatusAsync(visit, new SetAppointmentStatusRequest(AppointmentStatusCodes.Done));

        var board = (await new DashboardService(db, TimeProvider.System).GetAsync(day, day)).Today;
        Assert.Equal((2, 1, 1), (board.Total, board.Done, board.NotDone));

        // What the previous release writes, and what no release may.
        await db.Database.ExecuteSqlRawAsync("UPDATE appointments SET status = DEFAULT, status_reason = NULL");
        Assert.All(await calendar.GetCalendarAsync(day, day), a => Assert.Equal(AppointmentStatusCodes.Planned, a.Status));
        foreach (var wrong in new[]
        {
            "UPDATE appointments SET status = 'NotDone'", "UPDATE appointments SET status = 'Lost'", "UPDATE appointments SET status_reason = 'Rain'",
        })
        {
            await Assert.ThrowsAsync<Npgsql.PostgresException>(() => db.Database.ExecuteSqlRawAsync(wrong));
        }
    }

    [Fact]
    public async Task Planners_booking_the_same_person_at_once_leave_one_booking()
    {
        if (Server is null) return;

        var day = DateTime.UtcNow.Date.AddDays(7);
        int luigi, repair;
        List<int> quotes;
        await using (var db = Open())
        {
            var installer = new Installer { Name = "Luigi" };
            var client = new Client { Code = "C1", FullName = "Client" };
            db.AddRange(installer, client);
            await db.SaveChangesAsync();
            var confirmed = Enumerable.Range(1, Planners)
                .Select(n => new Quote { ClientId = client.Id, Number = n, CurrentStatus = QuoteStatusCodes.Confirmed }).ToList();
            var broken = new Repair { ClientId = client.Id, Description = "Leak" };
            db.AddRange(confirmed);
            db.Add(broken);
            await db.SaveChangesAsync();
            (luigi, repair, quotes) = (installer.Id, broken.Id, confirmed.Select(q => q.Id).ToList());
        }

        var refused = await Task.WhenAll(quotes.Select(quoteId => Task.Run(async () =>
        {
            await using var db = Open();
            try
            {
                await new InstallationService(db, new FakeCurrentUser(), new RecordingCalendarNotifier()).CreateAsync(
                    new UpsertScheduledInstallationRequest(quoteId, day, DaySlotCodes.FullDay, null, [luigi]));
                return 0;
            }
            catch (ScheduleConflictException)
            {
                return 1;
            }
        })));

        Assert.Equal(Planners - 1, refused.Sum());
        await using var check = Open();
        Assert.Equal(1, await check.AppointmentInstallers.CountAsync());

        // The same questions as SQL, both ways round between installations and repair visits.
        var repairs = new RepairService(check, new FakeCurrentUser());
        var visit = new SaveRepairScheduleEntryRequest(luigi, day, null);
        await Assert.ThrowsAsync<ScheduleConflictException>(() => repairs.AddScheduleEntryAsync(repair, visit));
        await using var fresh = Open();
        await new RepairService(fresh, new FakeCurrentUser()).AddScheduleEntryAsync(repair, visit with { AcceptConflicts = true });
        await using var third = Open();
        var error = await Assert.ThrowsAsync<ScheduleConflictException>(() =>
            new InstallationService(third, new FakeCurrentUser(), new RecordingCalendarNotifier()).CreateAsync(
                new UpsertScheduledInstallationRequest(
                    third.Quotes.First(q => !third.ScheduledInstallations.Any(s => s.QuoteId == q.Id)).Id, day, DaySlotCodes.FullDay, null, [luigi])));
        Assert.Equal(["Installation", "Repair"], error.Conflicts.Select(c => c.Kind));
    }
}
