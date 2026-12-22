using HvacErp.Application.Common;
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
            var quote = new Quote { Client = client, Number = number, CreatedAt = created, FinalPrice = value };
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
    public async Task Invalid_dates_are_rejected()
    {
        using var db = TestDb.Create();
        var sut = new StatisticsService(db, TimeProvider.System);
        await Assert.ThrowsAsync<BusinessRuleException>(() => sut.GetAsync(From, null));
        await Assert.ThrowsAsync<BusinessRuleException>(() => sut.GetAsync(To, From));
        await Assert.ThrowsAsync<BusinessRuleException>(() => sut.GetAsync(From, From.AddDays(366)));
    }
}
