using System.Globalization;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HvacErp.Application.Services;

/// <summary>Period counts and amounts aggregated in SQL over the scoped quotes.</summary>
public class StatisticsService(IAppDbContext context, TimeProvider clock) : IStatisticsService
{
    public async Task<StatisticsDto> GetAsync(DateOnly? from, DateOnly? to, int? storeId = null, int? operatorId = null,
        string? department = null, int? sourceId = null, CancellationToken cancellationToken = default)
    {
        var period = ReportPeriod.Of(from, to, clock);
        var (first, last, start, end) = (period.First, period.Last, period.Start, period.End);
        var quotes = Filtered(storeId, operatorId, department, sourceId);

        // A cohort is quote records created in the selected period. A quote counts once,
        // even if it has several confirmation events; revisions/versions are distinct records.
        var cohort = quotes.Where(q => q.CreatedAt >= start && q.CreatedAt < end);
        var issued = await cohort
            .GroupBy(q => new { q.CreatedAt.Year, q.CreatedAt.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count(), Value = g.Sum(q => q.FinalPrice) })
            .ToListAsync(cancellationToken);
        var converted = await cohort
            .Where(q => q.StatusEvents.Any(e => e.Status == QuoteStatusCodes.Confirmed && e.OccurredAt < end))
            .GroupBy(q => new { q.CreatedAt.Year, q.CreatedAt.Month })
            .Select(g => new { g.Key.Year, g.Key.Month, Count = g.Count(), Value = g.Sum(q => q.FinalPrice) })
            .ToListAsync(cancellationToken);

        // Purchases are first confirmations in the period, including quotes created earlier.
        // Through the quote, not the tenant-only events table, so the store scope still applies.
        var purchases = await quotes
            .Where(q => q.StatusEvents.Any(e => e.Status == QuoteStatusCodes.Confirmed && e.OccurredAt >= start && e.OccurredAt < end)
                && !q.StatusEvents.Any(e => e.Status == QuoteStatusCodes.Confirmed && e.OccurredAt < start))
            .Select(q => new
            {
                Yes = q.StatusEvents.Where(e => e.Status == QuoteStatusCodes.Confirmed).Min(e => e.OccurredAt),
                q.FinalPrice, q.MachinesPrice, q.InstallationPrice,
            })
            .ToListAsync(cancellationToken);
        var issuedByDay = await cohort.GroupBy(q => q.CreatedAt.Date).Select(g => new { Day = g.Key, Count = g.Count() }).ToListAsync(cancellationToken);

        // Fill empty months so the trend
        // does not imply missing data, including periods that cross a year boundary.
        var months = new List<StatisticsMonthDto>();
        var cursor = new DateOnly(first.Year, first.Month, 1);
        while (cursor <= last)
        {
            var sent = issued.FirstOrDefault(x => x.Year == cursor.Year && x.Month == cursor.Month);
            var won = converted.FirstOrDefault(x => x.Year == cursor.Year && x.Month == cursor.Month);
            months.Add(new StatisticsMonthDto(cursor.Year, cursor.Month, sent?.Count ?? 0, sent?.Value ?? 0m,
                won?.Count ?? 0, won?.Value ?? 0m));
            if (cursor.Year == last.Year && cursor.Month == last.Month) break;
            cursor = cursor.AddMonths(1);
        }

        static DateOnly MondayOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        var createdIn = issuedByDay.ToLookup(d => MondayOf(DateOnly.FromDateTime(d.Day)), d => d.Count);
        var confirmedIn = purchases.ToLookup(p => MondayOf(DateOnly.FromDateTime(p.Yes)));
        var weeks = new List<StatisticsWeekDto>();
        for (var monday = MondayOf(first); monday <= last; monday = monday.AddDays(7))
        {
            weeks.Add(new StatisticsWeekDto(monday, createdIn[monday].Sum(), confirmedIn[monday].Count()));
        }

        return new StatisticsDto(first, last, months.Sum(m => m.IssuedCount), months.Sum(m => m.IssuedValue),
            months.Sum(m => m.ConfirmedCount), months.Sum(m => m.ConfirmedValue),
            purchases.Count, purchases.Sum(p => p.FinalPrice), purchases.Sum(p => p.MachinesPrice), purchases.Sum(p => p.InstallationPrice), months, weeks,
            await GetCycleAsync(quotes, cohort, start, end, cancellationToken));
    }

    public async Task<SalesBreakdownDto> GetBreakdownAsync(SalesDimension by, DateOnly? from, DateOnly? to, int? storeId = null,
        int? operatorId = null, string? department = null, int? sourceId = null, CancellationToken cancellationToken = default)
    {
        var period = ReportPeriod.Of(from, to, clock);
        var (start, end) = (period.Start, period.End);
        var cohort = Filtered(storeId, operatorId, department, sourceId).Where(q => q.CreatedAt >= start && q.CreatedAt < end);
        var countsUnits = by is SalesDimension.Brand or SalesDimension.Unit or SalesDimension.Refrigerant;

        // By name, not by id: a unit is in every price list that has it, and is one row here.
        var lines = by switch
        {
            SalesDimension.Agent => cohort.Select(q => new Line { Quote = q, Name = q.Operator!.Name, Count = 1, Value = q.FinalPrice }),
            SalesDimension.Store => cohort.Select(q => new Line
            {
                Quote = q, Name = context.Stores.Where(s => s.Id == q.StoreId).Select(s => s.Name).FirstOrDefault(), Count = 1, Value = q.FinalPrice,
            }),
            SalesDimension.Department => cohort.Select(q => new Line { Quote = q, Name = q.Department, Count = 1, Value = q.FinalPrice }),
            SalesDimension.Source => cohort.Select(q => new Line { Quote = q, Name = q.Client.Source!.Description, Count = 1, Value = q.FinalPrice }),
            // Once under each incentive it has, and once under none.
            SalesDimension.Incentive => cohort.SelectMany(q => q.Incentives.DefaultIfEmpty(), (q, i) => new Line
            {
                Quote = q, Name = i!.IncentiveScheme.Label, Count = 1, Value = q.FinalPrice,
            }),
            SalesDimension.PriceRange => cohort.Select(q => new Line
            {
                Quote = q, Count = 1, Value = q.FinalPrice,
                Name = q.FinalPrice < 1000 ? "0-1000" : q.FinalPrice < 2000 ? "1000-2000" : q.FinalPrice < 3000 ? "2000-3000"
                    : q.FinalPrice < 5000 ? "3000-5000" : q.FinalPrice < 10000 ? "5000-10000" : "10000-",
            }),
            SalesDimension.Brand => cohort.SelectMany(q => q.Products, (q, p) => new Line
            {
                Quote = q, Name = p.Product.Brand, Count = p.Quantity, Value = p.DiscountedPrice * p.Quantity,
            }),
            SalesDimension.Unit => cohort.SelectMany(q => q.Products, (q, p) => new Line
            {
                Quote = q, Name = p.Product.Brand + " " + p.Product.Model, Count = p.Quantity, Value = p.DiscountedPrice * p.Quantity,
            }),
            // The gas is in the outdoor unit; its indoor units would only count it again.
            SalesDimension.Refrigerant => cohort.SelectMany(q => q.Products.Where(p => p.Role == ProductRole.ExternalUnit), (q, p) => new Line
            {
                Quote = q, Name = p.Product.RefrigerantGas, Count = p.Quantity, Value = p.DiscountedPrice * p.Quantity,
            }),
            _ => throw new BusinessRuleException($"The sales report has no breakdown by '{by}'."),
        };

        var rows = await lines
            .Select(l => new
            {
                Name = l.Name == "" ? null : l.Name,
                l.Count,
                l.Value,
                Won = l.Quote.StatusEvents.Any(e => e.Status == QuoteStatusCodes.Confirmed && e.OccurredAt < end),
            })
            .GroupBy(l => l.Name)
            .Select(g => new
            {
                Name = g.Key,
                IssuedCount = g.Sum(l => l.Count),
                IssuedValue = g.Sum(l => l.Value),
                ConfirmedCount = g.Sum(l => l.Won ? l.Count : 0),
                ConfirmedValue = g.Sum(l => l.Won ? l.Value : 0m),
            })
            .OrderByDescending(r => r.ConfirmedValue).ThenByDescending(r => r.IssuedValue).ThenBy(r => r.Name)
            .Take(BreakdownRows + 1)
            .ToListAsync(cancellationToken);

        // Price ranges read from the lowest up.
        if (by == SalesDimension.PriceRange) rows = rows.OrderBy(r => int.Parse(r.Name!.Split('-')[0], CultureInfo.InvariantCulture)).ToList();

        return new SalesBreakdownDto(by, countsUnits,
            rows.Take(BreakdownRows).Select(r => new SalesBreakdownRowDto(r.Name, r.IssuedCount, r.IssuedValue, r.ConfirmedCount, r.ConfirmedValue)).ToList(),
            rows.Count > BreakdownRows);
    }

    private const int BreakdownRows = 50;

    /// <summary>A quote, or the units of one of its lines, under the name it is counted by.</summary>
    private sealed class Line
    {
        public Quote Quote { get; init; } = null!;
        public string? Name { get; init; }
        public int Count { get; init; }
        public decimal Value { get; init; }
    }

    private IQueryable<Quote> Filtered(int? storeId, int? operatorId, string? department, int? sourceId)
    {
        var quotes = context.Quotes.AsNoTracking();
        if (storeId is { } store) quotes = quotes.Where(q => q.StoreId == store);
        if (operatorId is { } agent) quotes = quotes.Where(q => q.OperatorId == agent);
        if (!string.IsNullOrWhiteSpace(department)) quotes = quotes.Where(q => q.Department == department);
        if (sourceId is { } source) quotes = quotes.Where(q => q.Client.SourceId == source);
        return quotes;
    }

    private async Task<SalesCycleDto> GetCycleAsync(IQueryable<Quote> quotes, IQueryable<Quote> cohort, DateTime start,
        DateTime end, CancellationToken cancellationToken)
    {
        // A client says yes to a number once: a confirmed quote reopened as a revision is not won again.
        // One row per yes, with nothing of the client: the days, the median and the average are worked out here.
        var yeses = await quotes
            .Where(q => q.StatusEvents.Any(e => e.Status == QuoteStatusCodes.Confirmed && e.OccurredAt >= start && e.OccurredAt < end)
                && !context.Quotes.Any(o => o.StoreId == q.StoreId && o.Number == q.Number
                    && o.StatusEvents.Any(e => e.Status == QuoteStatusCodes.Confirmed && e.OccurredAt < start)))
            .Select(q => new
            {
                q.StoreId,
                q.Number,
                At = q.StatusEvents.Where(e => e.Status == QuoteStatusCodes.Confirmed).Min(e => e.OccurredAt),
                Made = context.Quotes.Where(o => o.StoreId == q.StoreId && o.Number == q.Number).Select(o => o.CreatedAt).ToList(),
            })
            .ToListAsync(cancellationToken);
        var won = yeses
            .GroupBy(y => (y.StoreId, y.Number))
            .Select(g => g.MinBy(y => y.At)!)
            .Select(y => (Days: Math.Max(0, (y.At - y.Made.Min()).TotalDays), Remakes: Math.Max(0, y.Made.Count(made => made <= y.At) - 1)))
            .ToList();

        var recalled = cohort.Where(q => q.StatusEvents.Any(r => r.Status == QuoteStatusCodes.Recalled && r.OccurredAt < end
            && !q.StatusEvents.Any(c => c.Status == QuoteStatusCodes.Confirmed && c.OccurredAt < r.OccurredAt)));
        var recalledCount = await recalled.CountAsync(cancellationToken);
        var recalledConfirmed = await recalled
            .CountAsync(q => q.StatusEvents.Any(e => e.Status == QuoteStatusCodes.Confirmed && e.OccurredAt < end), cancellationToken);

        var today = clock.GetUtcNow().UtcDateTime.Date;
        var (week, month, quarter) = (today.AddDays(-7), today.AddDays(-30), today.AddDays(-90));
        var ages = await quotes.Open(context)
            .GroupBy(q => q.CreatedAt >= week ? 0 : q.CreatedAt >= month ? 1 : q.CreatedAt >= quarter ? 2 : 3)
            .Select(g => new { Age = g.Key, Count = g.Count(), Value = g.Sum(q => q.FinalPrice) })
            .ToListAsync(cancellationToken);
        var open = new (int From, int? To)[] { (0, 7), (8, 30), (31, 90), (91, null) }
            .Select((age, i) => (age, Found: ages.FirstOrDefault(a => a.Age == i)))
            .Select(a => new OpenQuotesAgeDto(a.age.From, a.age.To, a.Found?.Count ?? 0, a.Found?.Value ?? 0m))
            .ToList();

        return new SalesCycleDto(won.Count,
            ReportPeriod.Median(won.Select(y => y.Days)),
            won.Count(y => y.Days <= 7), won.Count(y => y.Days <= 30),
            won.Count == 0 ? null : Math.Round(won.Average(y => y.Remakes), 1),
            recalledCount, recalledConfirmed, open);
    }
}
