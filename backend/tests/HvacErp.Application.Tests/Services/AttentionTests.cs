using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Modules;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Seed;

namespace HvacErp.Application.Tests.Services;

/// <summary>
/// What needs someone to step in: where each rule begins and ends, and that a count is what its list holds. Also, with
/// <c>POSTGRES_TEST_CONNECTION</c>, in SQL.
/// </summary>
public class AttentionTests
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");
    private static readonly DateTimeOffset Now = new(2026, 11, 5, 15, 0, 0, TimeSpan.Zero);
    private static readonly DateTime Today = Now.UtcDateTime.Date;
    private static readonly FakeCurrentUser Admin = new(role: UserRole.Admin);

    private static DateTime Ago(int days) => Today.AddDays(-days);

    private static DashboardService Dashboard(AppDbContext db, FakeCurrentUser user, IModuleSwitches? modules = null) =>
        new(db, new FixedClock(Now), modules, user);

    [Fact]
    public async Task Counts_what_its_lists_hold()
    {
        var db = TestDb.Create();
        TestDb.SeedDaySlots(db);
        db.RepairStatuses.AddRange(
            new RepairStatus { Code = RepairStatusCodes.New, Label = "New", SortOrder = 0 },
            new RepairStatus { Code = RepairStatusCodes.Closed, Label = "Closed", SortOrder = 7, IsTerminal = true });
        await db.SaveChangesAsync();
        await CheckAsync(db);
    }

    [Fact]
    public async Task Counts_what_its_lists_hold_on_postgres()
    {
        if (Server is null) return;

        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database=hvac_erp_attention_{Guid.NewGuid():N}").UseSnakeCaseNamingConvention().Options, TestDb.DefaultTenant);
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
        var client = new Client { Code = "A1", FullName = "Attended Srl" };
        var number = 0;
        Quote Add(int age, string status = QuoteStatusCodes.Draft, Action<Quote>? with = null)
        {
            var quote = new Quote { Client = client, Number = ++number, CreatedAt = Ago(age), CurrentStatus = status };
            with?.Invoke(quote);
            db.Quotes.Add(quote);
            return quote;
        }
        QuoteFollowUp Call(int daysAgo, int? doneDaysAgo = null) =>
            new() { DueDate = Ago(daysAgo), DoneAt = doneDaysAgo is { } done ? Ago(done) : null };
        QuoteStatusEvent News(int daysAgo) => new() { Status = QuoteStatusCodes.SurveyDone, OccurredAt = Ago(daysAgo) };

        // Idle: 1 and 2 by their age, 3 with old news only, 4 whose follow-up was done long ago.
        Add(31);
        Add(180);
        Add(90, QuoteStatusCodes.SurveyDone, q => { q.StatusEvents.Add(News(31)); q.UpdatedAt = Ago(40); });
        Add(90, with: q => q.FollowUps.Add(Call(50, doneDaysAgo: 45)));
        // Not idle: too new, too old, confirmed, news, an edit or a call since, or a call planned.
        Add(30);
        Add(181);
        Add(60, QuoteStatusCodes.Confirmed);
        Add(60, with: q => q.StatusEvents.Add(News(30)));
        Add(60, with: q => q.UpdatedAt = Ago(2));
        Add(60, with: q => q.FollowUps.Add(Call(9, doneDaysAgo: 8)));
        Add(60, with: q => q.FollowUps.Add(Call(-3)));
        // 12 has a revision, itself idle (counted once, as 12/1.1); an alternative of 13 was confirmed.
        Add(60);
        Add(60, with: q => { q.Number = --number; q.Revision = 1; });
        Add(60);
        Add(50, QuoteStatusCodes.Confirmed, q => { q.Number = --number; q.Version = 2; });

        // Overdue: 14, once for its two follow-ups. Due today is not yet overdue.
        var called = Add(70, with: q => { q.FollowUps.Add(Call(1)); q.FollowUps.Add(Call(20)); });
        Add(1, with: q => q.FollowUps.Add(Call(0)));

        ScheduledInstallation Install(int daysAgo, string? status = null, string slot = DaySlotCodes.Morning, int? halfDays = null)
        {
            var installation = new ScheduledInstallation { Quote = called, Date = Ago(daysAgo), Slot = slot, HalfDays = halfDays };
            if (status is not null) installation.Reach(status, status == AppointmentStatusCodes.NotDone ? "Nobody home" : null, Now.UtcDateTime);
            db.ScheduledInstallations.Add(installation);
            return installation;
        }
        // Late: yesterday, begun and never closed, one that ended yesterday, the oldest that counts.
        ScheduledInstallation[] late = [Install(1), Install(5, AppointmentStatusCodes.InProgress), Install(3, halfDays: 6), Install(60)];
        // Not late: today, over, still going on today (two ways), too long ago.
        Install(0);
        Install(2, AppointmentStatusCodes.Done);
        Install(2, AppointmentStatusCodes.NotDone);
        Install(1, halfDays: 3);
        Install(1, slot: DaySlotCodes.Afternoon, halfDays: 2);
        Install(61);

        Repair Fix(string status, params int[] visits)
        {
            var repair = new Repair { Client = client, Description = "Drip", Status = status };
            foreach (var daysAgo in visits) repair.ScheduleEntries.Add(new RepairScheduleEntry { Date = Ago(daysAgo) });
            db.Repairs.Add(repair);
            return repair;
        }
        var visited = Fix(RepairStatusCodes.New, 1, 4, -2);
        Fix(RepairStatusCodes.New, 0);
        Fix(RepairStatusCodes.New);
        Fix(RepairStatusCodes.Closed, 1);
        Fix(RepairStatusCodes.New, 2).ScheduleEntries.Single().Reach(AppointmentStatusCodes.Done, null, Now.UtcDateTime);

        await db.SaveChangesAsync();
        void Export(int quoteNumber, string status, DateTime createdAt) => db.ErpOrderExports.Add(new ErpOrderExport
        {
            QuoteId = db.Quotes.First(q => q.Number == quoteNumber).Id, Status = status, CreatedAt = createdAt, Connector = "Http", PayloadJson = "{}",
        });
        Export(1, ErpExportStatuses.Failed, Ago(9));
        Export(2, ErpExportStatuses.Pending, Now.UtcDateTime.AddHours(-24).AddMinutes(-1));
        Export(3, ErpExportStatuses.Pending, Now.UtcDateTime.AddHours(-24));
        Export(4, ErpExportStatuses.Sent, Ago(9));
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var counts = (await Dashboard(db, Admin).GetAttentionAsync(Today)).ToDictionary(a => a.Kind, a => a.Count);
        Assert.Equal(new Dictionary<string, int>
        {
            [Attention.IdleQuotes] = 5, [Attention.OverdueFollowUps] = 1, [Attention.LateInstallations] = 4, [Attention.LateVisits] = 1,
            [Attention.FailedExports] = 1, [Attention.StalledExports] = 1,
        }, counts);

        var quotes = new QuoteService(db, new QuoteNumberingService(db), new QuotePricingService(db), Admin);
        async Task<List<string>> Quotes(string kind)
        {
            var page = await quotes.ListAsync(new QuoteListQuery { Attention = kind, Today = Today, Sort = "number:asc" });
            Assert.Equal(counts[kind], page.Total);
            return [.. page.Items.Select(q => $"{q.Number}/{q.Version}.{q.Revision}")];
        }
        Assert.Equal(["1/1.0", "2/1.0", "3/1.0", "4/1.0", "12/1.1"], await Quotes(Attention.IdleQuotes));
        Assert.Equal(["14/1.0"], await Quotes(Attention.OverdueFollowUps));
        var installations = await new InstallationService(db, Admin, new RecordingCalendarNotifier())
            .ListAsync(new InstallationListQuery { Attention = Attention.LateInstallations, Today = Today });
        Assert.Equal(late.Select(i => i.Id).Order(), installations.Items.Select(i => i.Id).Order());
        var repairs = new RepairService(db, Admin);
        Assert.Equal([visited.Id], (await repairs.ListAsync(new RepairListQuery { Attention = Attention.LateVisits, Today = Today })).Items.Select(r => r.Id));

        // The company's own limits: the counts and their lists follow.
        var limits = new AttentionLimitsService(db, Admin);
        Assert.Equal(new AttentionLimitsDto(30, 180, 60, 24), await limits.GetAsync());
        await limits.UpdateAsync(new AttentionLimitsDto(IdleQuoteDays: 29, QuoteDays: 100, AppointmentDays: 4, StalledExportHours: 23));
        db.ChangeTracker.Clear();
        var own = (await Dashboard(db, Admin).GetAttentionAsync(Today)).ToDictionary(a => a.Kind, a => (a.Count, a.Limit));
        Assert.Equal(new Dictionary<string, (int, int?)>
        {
            // 5 joins and 2 is too old; of the installations the one yesterday and the long one; the order of 24 hours joins.
            [Attention.IdleQuotes] = (6, 29), [Attention.OverdueFollowUps] = (1, null), [Attention.LateInstallations] = (2, null),
            [Attention.LateVisits] = (1, null), [Attention.FailedExports] = (1, null), [Attention.StalledExports] = (2, 23),
        }, own);
        counts[Attention.IdleQuotes] = 6;
        Assert.Equal(["1/1.0", "3/1.0", "4/1.0", "5/1.0", "8/1.0", "12/1.1"], await Quotes(Attention.IdleQuotes));

        // A kind of another list is a mistake, not an empty list.
        await Assert.ThrowsAsync<BusinessRuleException>(() => repairs.ListAsync(new RepairListQuery { Attention = Attention.IdleQuotes }));
        await Assert.ThrowsAsync<BusinessRuleException>(() => quotes.ListAsync(new QuoteListQuery { Attention = "Everything" }));
    }

    [Fact]
    public async Task Orders_to_the_erp_are_for_an_admin_while_the_module_is_on_and_a_warehouse_sees_nothing()
    {
        var db = TestDb.Create();
        async Task<int> Kinds(UserRole role, IModuleSwitches? modules = null) =>
            (await Dashboard(db, new FakeCurrentUser(role: role), modules).GetAttentionAsync()).Count;

        Assert.Equal((6, 4), (await Kinds(UserRole.Admin), await Kinds(UserRole.Sales)));
        Assert.Equal(4, await Kinds(UserRole.Admin, new Off()));
        await Assert.ThrowsAsync<ForbiddenException>(() => Kinds(UserRole.Warehouse));
    }

    [Theory]
    [InlineData(0, 180, 60, 24)]
    [InlineData(30, 30, 60, 24)]
    [InlineData(30, 731, 60, 24)]
    [InlineData(30, 180, 0, 24)]
    [InlineData(30, 180, 60, 721)]
    public async Task Limits_stay_within_reason(int idle, int old, int appointment, int stalled)
    {
        var db = TestDb.Create();
        await Assert.ThrowsAsync<BusinessRuleException>(() =>
            new AttentionLimitsService(db, Admin).UpdateAsync(new AttentionLimitsDto(idle, old, appointment, stalled)));
        db.ChangeTracker.Clear();
        Assert.Equal(new AttentionLimitsDto(30, 180, 60, 24), await new AttentionLimitsService(db, Admin).GetAsync());
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class Off : IModuleSwitches
    {
        public bool IsEnabled(string module) => false;
        public IReadOnlyList<string> Enabled => [];
    }
}
