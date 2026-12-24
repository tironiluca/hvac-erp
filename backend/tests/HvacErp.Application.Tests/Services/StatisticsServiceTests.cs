using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Tests.Services;

public class StatisticsServiceTests
{
    private static readonly DateOnly From = new(2026, 12, 1);
    private static readonly DateOnly To = new(2027, 1, 31);

    [Fact]
    public async Task Cohort_and_first_confirmation_are_distinct_and_end_day_is_included()
    {
        using var db = TestDb.Create();
        var client = TestDb.AddClient(db);

        void Quote(int number, DateTime created, decimal value, params DateTime[] confirmations)
        {
            var quote = new Quote { Client = client, Number = number, CreatedAt = created, FinalPrice = value, MachinesPrice = value - 30m, InstallationPrice = 30m };
            foreach (var date in confirmations)
            {
                quote.StatusEvents.Add(new QuoteStatusEvent { Status = QuoteStatusCodes.Confirmed, OccurredAt = date });
            }
            db.Quotes.Add(quote);
        }

        var first = From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = To.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc);
        Quote(1, first, 100m, first.AddDays(1), first.AddDays(2));
        Quote(2, first, 200m, end.AddTicks(1)); // confirmed outside the period
        Quote(3, end, 300m); // inclusive last day
        Quote(4, first.AddDays(-8), 400m, end); // purchase from an older cohort
        Quote(5, first.AddDays(-8), 500m, first.AddDays(-1), first.AddDays(1)); // repeated event, not a new purchase
        Quote(6, end.AddTicks(1), 600m);
        await db.SaveChangesAsync();

        var result = await new StatisticsService(db, TimeProvider.System).GetAsync(From, To);

        Assert.Equal((3, 600m, 1, 100m), (result.IssuedCount, result.IssuedValue, result.CohortConfirmedCount, result.CohortConfirmedValue));
        Assert.Equal((2, 500m), (result.PurchaseCount, result.PurchaseValue));
        Assert.Equal((440m, 60m), (result.PurchaseUnitsValue, result.PurchaseInstallationValue));
        // Whole weeks from Monday, though only the days of the period count.
        Assert.All(result.Weeks, w => Assert.Equal(DayOfWeek.Monday, w.Monday.DayOfWeek));
        Assert.True(result.Weeks[0].Monday <= From && result.Weeks[^1].Monday.AddDays(6) >= To);
        Assert.Equal((result.IssuedCount, result.PurchaseCount), (result.Weeks.Sum(w => w.IssuedCount), result.Weeks.Sum(w => w.PurchaseCount)));
        Assert.Equal((1, 1), (result.Weeks[^1].IssuedCount, result.Weeks[^1].PurchaseCount));
        Assert.Equal([(2026, 12, 2, 1), (2027, 1, 1, 0)],
            result.Months.Select(m => (m.Year, m.Month, m.IssuedCount, m.ConfirmedCount)));
    }

    [Fact]
    public async Task Filter_only_narrows_and_empty_months_are_present()
    {
        using var db = TestDb.Create();
        var client = TestDb.AddClient(db);
        var source = new ClientSource { Description = "Source" };
        var agent = new Operator { Code = "A", Name = "Agent" };
        db.AddRange(source, agent);
        client.Source = source;
        var quote = new Quote { Client = client, Number = 1, Operator = agent, Department = QuoteDepartmentCodes.Field,
            CreatedAt = From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), FinalPrice = 42m };
        db.Add(quote);
        await db.SaveChangesAsync();

        var sut = new StatisticsService(db, TimeProvider.System);
        Assert.Equal(1, (await sut.GetAsync(From, To, operatorId: agent.Id, department: QuoteDepartmentCodes.Field, sourceId: source.Id)).IssuedCount);
        Assert.Equal(0, (await sut.GetAsync(From, To, department: QuoteDepartmentCodes.Store)).IssuedCount);
        var none = await sut.GetAsync(From, To, storeId: 999);
        Assert.Equal(0, none.IssuedCount);
        Assert.Equal([0, 0], none.Months.Select(m => m.IssuedCount));
    }

    [Fact]
    public async Task How_quotes_are_won_counts_a_number_once_from_its_first_quote_to_its_first_yes()
    {
        using var db = TestDb.Create();
        var client = TestDb.AddClient(db);
        var start = From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var today = To.ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);

        void Quote(int number, int version, int revision, DateTime created, params (string Status, DateTime At)[] events)
        {
            var quote = new Quote { Client = client, Number = number, Version = version, Revision = revision, CreatedAt = created, FinalPrice = 100m,
                CurrentStatus = events.Any(e => e.Status == QuoteStatusCodes.Confirmed) ? QuoteStatusCodes.Confirmed : QuoteStatusCodes.Draft };
            foreach (var (status, at) in events) quote.StatusEvents.Add(new QuoteStatusEvent { Status = status, OccurredAt = at });
            db.Quotes.Add(quote);
        }

        const string yes = QuoteStatusCodes.Confirmed, call = QuoteStatusCodes.Recalled;
        Quote(1, 1, 0, start, (yes, start.AddDays(2)));                                          // 2 days
        Quote(2, 1, 0, start.AddDays(-10));                                                      // the first of its number…
        Quote(2, 1, 1, start.AddDays(1), (call, start.AddDays(5)), (yes, start.AddDays(10)));    // …won after 20 days, one remake
        Quote(2, 2, 0, start.AddDays(11), (yes, start.AddDays(12)));                             // no second yes, no remake before it
        Quote(3, 1, 0, start.AddDays(-50));
        Quote(3, 1, 1, start.AddDays(-9), (yes, start.AddDays(-8)));                             // won before the period
        Quote(3, 1, 2, start.AddDays(3), (yes, start.AddDays(4)));                               // reopened: not won again
        Quote(4, 1, 0, start.AddDays(-40), (yes, start.AddDays(20)), (call, start.AddDays(21))); // 60 days
        Quote(5, 1, 0, today.AddDays(-7), (call, today.AddDays(-1)));                            // open, 7 days old
        Quote(6, 1, 0, today.AddDays(-9));                                                       // replaced
        Quote(6, 1, 1, today.AddDays(-8));                                                       // open, 8 days old
        Quote(7, 1, 0, today.AddDays(-91));                                                      // open, 91 days old
        await db.SaveChangesAsync();

        var cycle = (await new StatisticsService(db, new FixedClock(today)).GetAsync(From, To)).Cycle;

        Assert.Equal((3, 20d, 1, 2, 0.3), (cycle.ClosedCount, cycle.MedianDays, cycle.ClosedWithin7Days, cycle.ClosedWithin30Days, cycle.AverageRemakes));
        Assert.Equal((2, 1), (cycle.RecalledCount, cycle.RecalledConfirmedCount));
        Assert.Equal([(0, 7, 1), (8, 30, 1), (31, 90, 0), (91, null, 1)], cycle.Open.Select(o => (o.FromDays, o.ToDays, o.Count)));

        var none = (await new StatisticsService(db, new FixedClock(today)).GetAsync(From, To, storeId: 999)).Cycle;
        Assert.Equal((0, null, null, 0), (none.ClosedCount, none.MedianDays, none.AverageRemakes, none.Open.Sum(o => o.Count)));
    }

    [Fact]
    public async Task A_breakdown_counts_quotes_by_who_and_where_and_units_by_what()
    {
        using var db = TestDb.Create();
        var client = TestDb.AddClient(db);
        client.Source = new ClientSource { Description = "Web" };
        var walkIn = TestDb.AddClient(db);
        var agent = new Operator { Code = "A", Name = "Agent" };
        var list = new ProductPriceList { Description = "List" };
        var other = new ProductPriceList { Description = "Other list" };
        Product Unit(ProductPriceList of, string brand, string model, string? gas) => new() { PriceList = of, Brand = brand, Model = model, RefrigerantGas = gas };
        var outdoor = Unit(list, "Acme", "Out", "R32");
        var same = Unit(other, "Acme", "Out", "R32");
        var indoor = Unit(list, "Acme", "In", "R32");
        var old = Unit(list, "Old", "Out", "");
        var day = From.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

        void Quote(int number, Client of, Operator? by, decimal value, DateTime? yes, params (Product Product, ProductRole Role, int Quantity, decimal Net)[] units)
        {
            var quote = new Quote { Client = of, Number = number, Operator = by, CreatedAt = day, FinalPrice = value };
            if (yes is { } at) quote.StatusEvents.Add(new QuoteStatusEvent { Status = QuoteStatusCodes.Confirmed, OccurredAt = at });
            foreach (var (product, role, quantity, net) in units)
            {
                quote.Products.Add(new QuoteProduct { Product = product, Role = role, Quantity = quantity, DiscountedPrice = net });
            }
            db.Quotes.Add(quote);
        }

        const ProductRole outside = ProductRole.ExternalUnit, inside = ProductRole.InternalUnit;
        Quote(1, client, agent, 1000m, day.AddDays(1), (outdoor, outside, 1, 300m), (indoor, inside, 2, 100m));
        Quote(2, client, agent, 500m, null, (same, outside, 1, 290m));
        Quote(3, walkIn, null, 800m, To.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc).AddDays(1), (old, outside, 1, 200m)); // yes after the period
        await db.SaveChangesAsync();

        var sut = new StatisticsService(db, TimeProvider.System);
        async Task<IEnumerable<(string?, int, decimal, int, decimal)>> By(SalesDimension by) =>
            (await sut.GetBreakdownAsync(by, From, To)).Rows.Select(r => (r.Name, r.IssuedCount, r.IssuedValue, r.ConfirmedCount, r.ConfirmedValue));

        Assert.Equal([("Agent", 2, 1500m, 1, 1000m), (null, 1, 800m, 0, 0m)], await By(SalesDimension.Agent));
        Assert.Equal([("Web", 2, 1500m, 1, 1000m), (null, 1, 800m, 0, 0m)], await By(SalesDimension.Source));
        Assert.Equal([(QuoteDepartmentCodes.Store, 3, 2300m, 1, 1000m)], await By(SalesDimension.Department));
        Assert.Equal([("Acme", 4, 790m, 3, 500m), ("Old", 1, 200m, 0, 0m)], await By(SalesDimension.Brand));
        Assert.Equal([("Acme Out", 2, 590m, 1, 300m), ("Acme In", 2, 200m, 2, 200m), ("Old Out", 1, 200m, 0, 0m)], await By(SalesDimension.Unit));
        Assert.Equal([("R32", 2, 590m, 1, 300m), (null, 1, 200m, 0, 0m)], await By(SalesDimension.Refrigerant));
        Assert.Empty((await sut.GetBreakdownAsync(SalesDimension.Brand, From, To, storeId: 999)).Rows);

        // Under each incentive it has, or under none; price ranges from the lowest up, each without its upper end.
        var bonus = new IncentiveScheme { Code = "BONUS", Label = "Bonus" };
        var heat = new IncentiveScheme { Code = "HEAT", Label = "Heat account" };
        var quotes = await db.Quotes.OrderBy(q => q.Number).ToListAsync();
        quotes[0].Incentives.Add(new QuoteIncentive { IncentiveScheme = bonus });
        quotes[0].Incentives.Add(new QuoteIncentive { IncentiveScheme = heat });
        quotes[1].Incentives.Add(new QuoteIncentive { IncentiveScheme = bonus });
        await db.SaveChangesAsync();
        Assert.Equal([("Bonus", 2, 1500m, 1, 1000m), ("Heat account", 1, 1000m, 1, 1000m), (null, 1, 800m, 0, 0m)], await By(SalesDimension.Incentive));
        Assert.Equal([("0-1000", 2, 1300m, 0, 0m), ("1000-2000", 1, 1000m, 1, 1000m)], await By(SalesDimension.PriceRange));
    }

    [Fact]
    public async Task Fun_facts_tell_the_records_of_a_period_and_nothing_where_there_is_none()
    {
        using var db = TestDb.Create();
        TestDb.SeedFGasLookups(db);
        var client = TestDb.AddClient(db);
        var list = new ProductPriceList { Description = "List" };
        Product Unit(string model, string? gas, decimal? btu) => new() { PriceList = list, Brand = "Acme", Model = model, RefrigerantGas = gas, MaxBtu = btu };
        var (light, heavy, unknown, indoor) = (Unit("Light", "r32 ", 9000m), Unit("Heavy", "R410A", 18000m), Unit("Unknown", "R999", null), Unit("In", "R410A", 9000m));
        const string yes = QuoteStatusCodes.Confirmed;

        Quote Quote(int number, int revision, DateTime created, decimal value, DateTime? confirmed, params (Product Product, ProductRole Role, int Quantity)[] units)
        {
            var quote = new Quote { Client = client, Number = number, Revision = revision, CreatedAt = created, FinalPrice = value };
            if (confirmed is { } at) quote.StatusEvents.Add(new QuoteStatusEvent { Status = yes, OccurredAt = at });
            foreach (var (product, role, quantity) in units) quote.Products.Add(new QuoteProduct { Product = product, Role = role, Quantity = quantity });
            db.Quotes.Add(quote);
            return quote;
        }

        // 2026-12-03 is a Thursday: yeses on Thursday, Friday and, over the weekend, Monday; then on a Wednesday and a Tuesday.
        var thursday = new DateTime(2026, 12, 3, 10, 0, 0, DateTimeKind.Utc);
        const ProductRole outside = ProductRole.ExternalUnit, inside = ProductRole.InternalUnit;
        var first = Quote(1, 0, thursday.AddHours(-30), 100m, thursday, (light, outside, 2), (indoor, inside, 5));
        var quick = Quote(2, 0, thursday.AddDays(1).AddHours(-1.5), 200m, thursday.AddDays(1), (heavy, outside, 1));
        Quote(3, 0, thursday.AddDays(-9), 50m, null);
        Quote(3, 1, thursday.AddDays(-8), 50m, null);
        var haggled = Quote(3, 2, thursday.AddDays(-7), 250m, thursday.AddDays(4), (unknown, outside, 1));
        Quote(4, 0, thursday.AddDays(-9), 180m, thursday.AddDays(4).AddHours(1));
        Quote(5, 0, thursday.AddDays(6), 300m, thursday.AddDays(6));   // brought in with its yes: no record of speed
        Quote(6, 0, thursday.AddDays(-20), 90m, thursday.AddDays(12));
        void Install(Quote quote, DateTime day, string status = AppointmentStatusCodes.Done)
        {
            var installation = new ScheduledInstallation { Date = day.Date, Slot = DaySlotCodes.FullDay };
            installation.Reach(status, status == AppointmentStatusCodes.NotDone ? "Rain" : null, day);
            quote.ScheduledInstallations.Add(installation);
        }

        Install(first, thursday.AddDays(2));
        Install(first, thursday.AddDays(3)); // a second day of the same work
        Install(quick, thursday.AddDays(5), AppointmentStatusCodes.NotDone);
        Install(haggled, thursday.AddDays(6)); // its unit has no known power
        await db.SaveChangesAsync();

        var today = thursday.AddDays(20);
        var facts = await new StatisticsService(db, new FixedClock(today)).GetFunFactsAsync(From, To);

        Assert.Equal((From, To), (facts.From, facts.To));
        Assert.Equal(new InstalledPowerDto(18000m, 2), facts.Installed);
        Assert.Equal(new FavouriteWeekdayDto(DayOfWeek.Monday, 2, 6), facts.FavouriteWeekday);
        Assert.Equal(new RecordDayDto(new DateOnly(2026, 12, 7), 2, 430m), facts.RecordDay);
        Assert.Equal(new WinningStreakDto(new DateOnly(2026, 12, 3), new DateOnly(2026, 12, 7), 3), facts.LongestStreak);
        Assert.Equal(new FastestYesDto(quick.Id, quick.DisplayNumber(), 1.5), facts.FastestYes);
        Assert.Equal(new MostRemadeQuoteDto(haggled.Id, haggled.DisplayNumber(), 2), facts.MostRemade);
        Assert.Equal(2 / 3d, facts.LowGwpShare); // two of three with a known gas

        // An installation still to come is no power installed yet.
        Assert.Null((await new StatisticsService(db, new FixedClock(thursday)).GetFunFactsAsync(From, To)).Installed);
        var none = await new StatisticsService(db, new FixedClock(today)).GetFunFactsAsync(From, To, storeId: 999);
        Assert.Equal(new FunFactsDto(From, To, null, null, null, null, null, null, null), none);
    }

    private sealed class FixedClock(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now);
    }

    [Fact]
    public async Task Invalid_dates_are_rejected()
    {
        using var db = TestDb.Create();
        var sut = new StatisticsService(db, TimeProvider.System);
        await Assert.ThrowsAsync<BusinessRuleException>(() => sut.GetAsync(From, null));
        await Assert.ThrowsAsync<BusinessRuleException>(() => sut.GetAsync(To, From));
        await Assert.ThrowsAsync<BusinessRuleException>(() => sut.GetAsync(From, From.AddDays(366)));
    }
}
