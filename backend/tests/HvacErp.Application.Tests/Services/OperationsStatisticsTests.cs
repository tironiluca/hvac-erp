using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Seed;

namespace HvacErp.Application.Tests.Services;

/// <summary>How the work goes in a period, in memory and, with <c>POSTGRES_TEST_CONNECTION</c>, in SQL.</summary>
public class OperationsStatisticsTests
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");
    private static readonly DateOnly From = new(2026, 11, 1), To = new(2026, 11, 30);

    private static DateTime Day(int day, int hour = 0) => new DateTime(2026, 11, 1, hour, 0, 0, DateTimeKind.Utc).AddDays(day - 1);

    [Fact]
    public async Task Tells_how_long_work_waits_and_how_it_ends()
    {
        var db = TestDb.Create();
        TestDb.SeedDaySlots(db);
        db.RepairStatuses.AddRange(
            new RepairStatus { Code = RepairStatusCodes.New, Label = "New", SortOrder = 0 },
            new RepairStatus { Code = RepairStatusCodes.ClosedByInstallers, Label = "Closed by installers", SortOrder = 6, IsTerminal = true },
            new RepairStatus { Code = RepairStatusCodes.Closed, Label = "Closed", SortOrder = 7, IsTerminal = true });
        await db.SaveChangesAsync();
        await CheckAsync(db);
    }

    [Fact]
    public async Task Tells_how_long_work_waits_and_how_it_ends_on_postgres()
    {
        if (Server is null) return;

        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database=hvac_erp_operations_{Guid.NewGuid():N}").UseSnakeCaseNamingConvention().Options, TestDb.DefaultTenant);
        try
        {
            await db.Database.MigrateAsync();
            await DevDataSeeder.SeedAsync(db);
            await CheckAsync(db);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync();
        }
    }

    [Fact]
    public async Task A_crew_of_every_store_is_as_busy_in_a_store_nobody_here_sees()
    {
        const int otherStore = 2;
        var database = $"operations-{Guid.NewGuid():N}";
        await using (var both = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, [Store.DefaultId, otherStore], otherStore), database))
        {
            var shared = new Installer { Name = "Shared", Crew = 1 };
            both.Installers.AddRange(shared, new Installer { Name = "Theirs", Crew = 1, StoreId = otherStore });
            both.Appointments.Add(new ScheduledInstallation
            {
                Quote = new Quote { Client = new Client { Code = "O3", FullName = "Elsewhere Srl" }, Number = 1 },
                Date = Day(9), Slot = DaySlotCodes.FullDay, Installers = [new AppointmentInstaller { Installer = shared }],
            });
            await both.SaveChangesAsync();
        }

        async Task<OperationsDto> In(ITenantContext tenant) => await new OperationsStatisticsService(TestDb.Create(tenant, database), TimeProvider.System).GetAsync(From, To);
        var here = await In(TestDb.DefaultTenant);
        Assert.Equal(0, here.Jobs.Open); // the job itself stays theirs
        var crew = Assert.Single(here.Crews);
        Assert.Equal((1, null, 1, 2), (crew.Crew, crew.StoreId, crew.Installers, crew.BookedHalfDays));

        // Another company has neither the crew nor its work.
        Assert.Empty((await In(FixedTenantContext.For(2, 3))).Crews);
    }

    private static async Task CheckAsync(AppDbContext db)
    {
        var client = new Client { Code = "O1", FullName = "Operated Srl" };
        var number = 0;
        void Install(DateTime[] yes, params (DateTime Date, string? Status, int? HalfDays)[] days)
        {
            var quote = new Quote { Client = client, Number = ++number, CreatedAt = Day(-90) };
            foreach (var at in yes) quote.StatusEvents.Add(new QuoteStatusEvent { Status = QuoteStatusCodes.Confirmed, OccurredAt = at });
            foreach (var (date, status, halfDays) in days)
            {
                var installation = new ScheduledInstallation { Quote = quote, Date = date, HalfDays = halfDays };
                if (status is not null) installation.Reach(status, status == AppointmentStatusCodes.NotDone ? "Rain" : null, date);
                db.ScheduledInstallations.Add(installation);
            }
        }
        const string done = AppointmentStatusCodes.Done, notDone = AppointmentStatusCodes.NotDone;
        Install([Day(1, 18), Day(9)], (Day(11), done, null), (Day(20), null, null));   // 10 days from the first yes, whatever the hour
        Install([Day(-28)], (Day(2), notDone, null), (Day(12), done, null));           // 40: the day it was not done is no installation
        Install([Day(20)], (Day(15), done, null));                                     // 0: installed before the yes was written down
        Install([], (Day(16), done, null));                                            // never confirmed
        Install([Day(-5)], (Day(-1), done, null), (Day(17), done, null));              // first installed before the period
        Install([Day(28)], (Day(30), null, 4));                                        // 2; ends after the period

        void Fix(RepairType type, DateTime inserted, params (string Status, DateTime At)[] events)
        {
            var repair = new Repair { Client = client, Description = "Drip", Type = type, InsertedAt = inserted, Status = events[^1].Status };
            foreach (var (status, at) in events) repair.StatusEvents.Add(new RepairStatusEvent { Status = status, OccurredAt = at });
            db.Repairs.Add(repair);
        }
        const string opened = RepairStatusCodes.New, byInstallers = RepairStatusCodes.ClosedByInstallers, closed = RepairStatusCodes.Closed;
        Fix(RepairType.Repair, Day(1), (opened, Day(1)), (byInstallers, Day(4)), (closed, Day(25)));          // 3: the office closed it later
        Fix(RepairType.Repair, Day(-10), (opened, Day(-10)), (closed, Day(-5)), (opened, Day(3)), (closed, Day(10))); // 20: reopened
        Fix(RepairType.Repair, Day(5), (opened, Day(5)), (closed, Day(6)), (opened, Day(7)));                 // open again
        Fix(RepairType.Repair, Day(-9), (opened, Day(-9)), (byInstallers, Day(0)), (closed, Day(8)));         // closed before the period
        Fix(RepairType.Repair, Day(30, 23), (opened, Day(30, 23)), (closed, Day(31)));                        // closed after it
        Fix(RepairType.Revision, Day(2), (opened, Day(2)));

        // A visit counts among the jobs, reserved time does not.
        var visit = new RepairScheduleEntry { Repair = new Repair { Client = client, Description = "Noise", InsertedAt = Day(-60) }, Date = Day(9) };
        visit.Reach(done, null, Day(9));
        db.RepairScheduleEntries.Add(visit);
        db.Appointments.Add(new TimeBlock { Date = Day(9), Notes = "Course" });
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var sut = new OperationsStatisticsService(db, TimeProvider.System);
        var found = await sut.GetAsync(From, To);
        Assert.Equal(new LeadTimeDto(4, 6, 3), found.Installations);
        Assert.Equal([new RepairTurnaroundDto(RepairType.Repair, 3, 2, 11.5, 1), new RepairTurnaroundDto(RepairType.Revision, 1, 0, null, 0)],
            found.Repairs.OrderBy(r => r.Type == RepairType.Revision));
        Assert.Equal(new JobResultsDto(6, 1, 1), found.Jobs);


        var elsewhere = await sut.GetAsync(From, To, storeId: 987654);
        Assert.Equal((new LeadTimeDto(0, null, 0), new JobResultsDto(0, 0, 0)), (elsewhere.Installations, elsewhere.Jobs));
        Assert.All(elsewhere.Repairs, r => Assert.Equal((0, 0), (r.OpenedCount, r.ClosedCount)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => sut.GetAsync(From, null));
        await CheckCrewsAsync(db);
    }

    /// <summary>The first two weeks of March 2027: Monday the 1st to Sunday the 14th, 20 half-days from Monday to Friday.</summary>
    private static async Task CheckCrewsAsync(AppDbContext db)
    {
        static DateTime March(int day) => new(2027, 3, day, 0, 0, 0, DateTimeKind.Utc);
        foreach (var seeded in await db.Installers.ToListAsync()) seeded.Active = false;
        var ann = new Installer { Name = "Ann", Crew = 1 };
        var bob = new Installer { Name = "Bob", Crew = 1 };
        var cat = new Installer { Name = "Cat", Crew = 2, StoreId = Store.DefaultId };
        var dan = new Installer { Name = "Dan" };
        db.Installers.AddRange(ann, bob, cat, dan, new Installer { Name = "Gone", Crew = 2, Active = false });
        db.DaysOff.AddRange(
            new DayOff { Name = "Patron saint", FirstDay = March(3), LastDay = March(3) },                  // everyone: 18 left
            new DayOff { Installer = bob, FirstDay = March(11), LastDay = March(20) },                      // Bob: 14
            new DayOff { Installer = cat, FirstDay = March(4), LastDay = March(4), Slot = DaySlotCodes.Morning }); // Cat: 17
        var repair = new Repair { Client = new Client { Code = "O2", FullName = "Visited Srl" }, Description = "Noise" };
        var quote = new Quote { Client = repair.Client, Number = 900, CreatedAt = March(1) };
        void Book(Appointment appointment, DateTime date, string? slot, int? halfDays, params Installer[] who)
        {
            (appointment.Date, appointment.Slot, appointment.HalfDays) = (date, slot, halfDays);
            foreach (var installer in who) appointment.Installers.Add(new AppointmentInstaller { Installer = installer });
            db.Appointments.Add(appointment);
        }
        Book(new ScheduledInstallation { Quote = quote }, new DateTime(2027, 2, 28, 0, 0, 0, DateTimeKind.Utc), DaySlotCodes.FullDay, 5, ann, bob); // on Monday 2, on Tuesday 1
        Book(new ScheduledInstallation { Quote = quote }, March(12), DaySlotCodes.FullDay, 4, ann);         // Friday 2, and a Saturday
        Book(new RepairScheduleEntry { Repair = repair }, March(5), null, null, cat);                       // three visits in a day: 2
        Book(new RepairScheduleEntry { Repair = repair }, March(5), null, null, cat);
        Book(new RepairScheduleEntry { Repair = repair }, March(5), DaySlotCodes.Morning, null, cat);
        Book(new RepairScheduleEntry { Repair = repair }, March(4), null, null, cat);                       // the afternoon, when Cat is in
        Book(new RepairScheduleEntry { Repair = repair }, March(3), DaySlotCodes.Morning, null, cat);       // on the closed day
        Book(new TimeBlock { Notes = "Course" }, March(8), DaySlotCodes.FullDay, 4, dan);                   // Dan: 14
        var missed = new ScheduledInstallation { Quote = quote };
        Book(missed, March(10), DaySlotCodes.FullDay, null, dan);
        missed.Reach(AppointmentStatusCodes.NotDone, "Rain", March(10));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var sut = new OperationsStatisticsService(db, TimeProvider.System);
        var (from, to) = (new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 14));
        async Task<IEnumerable<(int?, int?, int, int, int, int)>> Crews(int? storeId = null) => (await sut.GetAsync(from, to, storeId)).Crews
            .Select(c => (c.Crew, c.StoreId, c.Installers, c.AvailableHalfDays, c.BookedHalfDays, c.ExtraHalfDays));
        (int?, int?, int, int, int, int)[] all = [(1, null, 2, 32, 8, 2), (2, Store.DefaultId, 1, 17, 3, 1), (null, null, 1, 14, 0, 0)];
        Assert.Equal(all, await Crews());
        Assert.Equal(all, await Crews(Store.DefaultId));
        Assert.Empty(await Crews(987654));
    }
}
