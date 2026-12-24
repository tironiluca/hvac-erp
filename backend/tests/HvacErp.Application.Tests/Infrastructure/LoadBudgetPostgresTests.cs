using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Xunit.Abstractions;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Pricing;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;
using HvacErp.Infrastructure.Persistence.Seed;

namespace HvacErp.Application.Tests.Infrastructure;

/// <summary>
/// The performance budget of the roadmap (§20): with ten times the demo dataset
/// (<c>seed-demo --scale 10</c>, about 1 300 clients, 2 200 quotes, 1 600 repairs, 500 catalogue
/// units), the list screens, the product picker and the toolbar search each answer within
/// <see cref="Budget"/> on Postgres. The median of a few runs after a warm-up is measured, so one slow
/// round trip on a busy runner does not fail the build; the table is written to the test output.
/// Runs only when <c>POSTGRES_TEST_CONNECTION</c> is set.
/// </summary>
public class LoadBudgetPostgresTests(ITestOutputHelper output)
{
    private static readonly string? Server = Environment.GetEnvironmentVariable("POSTGRES_TEST_CONNECTION");

    /// <summary>The dataset multiplier the budget is stated for.</summary>
    private const int LoadScale = 10;

    /// <summary>The slowest median a single call may take: well under the 1 s a list may feel instant in.</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromMilliseconds(300);

    private const int Runs = 5;

    private static AppDbContext Open(string database) =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseNpgsql($"{Server};Database={database}")
            .UseSnakeCaseNamingConvention()
            .Options, TestDb.DefaultTenant);

    [Fact]
    public async Task List_screens_and_searches_stay_within_budget_on_ten_times_the_demo()
    {
        if (Server is null) return;

        var database = $"hvac_erp_load_{Guid.NewGuid():N}";
        await using var seed = Open(database);
        try
        {
            await seed.Database.MigrateAsync();
            await DemoDataSeeder.SeedAsync(seed, LoadScale);

            // A fresh context, like a request: nothing tracked from the seed, statistics up to date.
            await using var db = Open(database);
            await db.Database.ExecuteSqlRawAsync("ANALYZE");
            Assert.True(await db.Quotes.CountAsync() >= 2000, "the ×10 dataset was not seeded");

            var user = new FakeCurrentUser();
            var clients = new ClientService(db, new FakeCurrentUser());
            var merges = new ClientMergeService(db, clients, new FakeCurrentUser(role: UserRole.Admin), TimeProvider.System);
            var quotes = new QuoteService(db, new QuoteNumberingService(db), new QuotePricingService(db), user);
            var repairs = new RepairService(db, user);
            var installations = new InstallationService(db, user, new RecordingCalendarNotifier());
            var calendar = TestDb.CalendarOf(db);
            var lookups = new LookupService(db);
            var dashboard = new DashboardService(db, TimeProvider.System, currentUser: new FakeCurrentUser(role: UserRole.Admin));
            var search = new SearchService(db);

            var checks = new (string Name, Func<Task<int>> Run)[]
            {
                ("clients, first page", async () => (await clients.ListAsync(new ClientListQuery())).Items.Count),
                ("clients, last page", async () => (await clients.ListAsync(new ClientListQuery { Page = 52 })).Items.Count),
                ("clients, search", async () => (await clients.ListAsync(new ClientListQuery { Search = "ross" })).Items.Count),
                ("clients, who it may already be", async () => (await clients.FindMatchesAsync(new ClientMatchRequest("RSSMRA80A01F205X", "02 5550199", "333 5550199", "no.one@example.com"))).Count + 1),
                ("clients, possible duplicates", async () => (await merges.ListDuplicatesAsync(new PageRequest())).Total + 1),
                ("quotes, first page", async () => (await quotes.ListAsync(new QuoteListQuery())).Items.Count),
                ("quotes, by status", async () => (await quotes.ListAsync(new QuoteListQuery { Status = "Confirmed" })).Items.Count),
                ("quotes, by client name", async () => (await quotes.ListAsync(new QuoteListQuery { Sort = "client" })).Items.Count),
                ("quotes, search", async () => (await quotes.ListAsync(new QuoteListQuery { Search = "bianchi" })).Items.Count),
                ("dashboard, attention", async () => (await dashboard.GetAttentionAsync()).Sum(a => a.Count) + 1),
                ("quotes, idle", async () => (await quotes.ListAsync(new QuoteListQuery { Attention = Attention.IdleQuotes })).Total + 1),
                ("statistics, a year", async () => (await new StatisticsService(db, TimeProvider.System)
                    .GetAsync(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-365), DateOnly.FromDateTime(DateTime.UtcNow))).IssuedCount),
                ("statistics, by unit", async () => (await new StatisticsService(db, TimeProvider.System)
                    .GetBreakdownAsync(SalesDimension.Unit, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-365), DateOnly.FromDateTime(DateTime.UtcNow))).Rows.Count),
                ("statistics, by incentive", async () => (await new StatisticsService(db, TimeProvider.System)
                    .GetBreakdownAsync(SalesDimension.Incentive, DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-365), DateOnly.FromDateTime(DateTime.UtcNow))).Rows.Count),
                ("statistics, fun facts", async () => (await new StatisticsService(db, TimeProvider.System)
                    .GetFunFactsAsync(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-365), DateOnly.FromDateTime(DateTime.UtcNow))).RecordDay?.Count ?? 0),
                ("statistics, how the work goes", async () => (await new OperationsStatisticsService(db, TimeProvider.System)
                    .GetAsync(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-365), DateOnly.FromDateTime(DateTime.UtcNow))).Installations.Count),
                ("repairs, first page", async () => (await repairs.ListAsync(new RepairListQuery())).Items.Count),
                ("repairs, search", async () => (await repairs.ListAsync(new RepairListQuery { Search = "perdita" })).Items.Count),
                ("installations, first page", async () => (await installations.ListAsync(new InstallationListQuery())).Items.Count),
                ("calendar, six weeks", async () => (await calendar.GetCalendarAsync(DateTime.UtcNow.Date.AddDays(-21), DateTime.UtcNow.Date.AddDays(21))).Count),
                ("jobs to plan, first page", async () => (await calendar.ListUnscheduledAsync(new UnscheduledJobQuery())).Items.Count),
                ("jobs to plan, search", async () => (await calendar.ListUnscheduledAsync(new UnscheduledJobQuery { Search = "ross" })).Items.Count),
                ("product picker, browse", async () => (await lookups.GetProductsAsync(new ProductLookupQuery { Category = "Outdoor", Limit = 21 })).Count),
                ("product picker, search", async () => (await lookups.GetProductsAsync(new ProductLookupQuery { Category = "Indoor", Search = "daikin 25", Limit = 21 })).Count),
                ("toolbar search", async () => { var r = await search.SearchAsync("ross", 5); return r.Clients.Items.Count + r.Quotes.Items.Count + r.Repairs.Items.Count; }),
            };

            var slow = new List<string>();
            output.WriteLine($"{"query",-28} {"rows",5} {"median",9} {"max",9}");
            foreach (var (name, run) in checks)
            {
                var rows = await run(); // warm-up: plan caches, connection, JIT
                var times = new List<double>(Runs);
                for (var i = 0; i < Runs; i++)
                {
                    var watch = Stopwatch.StartNew();
                    await run();
                    times.Add(watch.Elapsed.TotalMilliseconds);
                }
                times.Sort();
                var median = times[Runs / 2];
                output.WriteLine($"{name,-28} {rows,5} {median,7:0.0}ms {times[^1],7:0.0}ms");
                if (median > Budget.TotalMilliseconds) slow.Add($"{name}: {median:0} ms");
                Assert.True(rows > 0, $"{name} returned nothing: the check no longer measures a real page");
            }

            Assert.True(slow.Count == 0, $"Over the {Budget.TotalMilliseconds} ms budget: {string.Join(", ", slow)}");
        }
        finally
        {
            await seed.Database.EnsureDeletedAsync();
        }
    }
}
