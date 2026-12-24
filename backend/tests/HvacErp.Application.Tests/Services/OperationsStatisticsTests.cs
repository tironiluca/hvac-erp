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
    }
}
