using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HvacErp.Application.Services;

/// <summary>Period counts and amounts aggregated in SQL over the scoped quotes.</summary>
public class StatisticsService(IAppDbContext context, TimeProvider clock) : IStatisticsService
{
    public async Task<StatisticsDto> GetAsync(DateOnly? from, DateOnly? to, int? storeId = null, int? operatorId = null,
        string? department = null, int? sourceId = null, CancellationToken cancellationToken = default)
    {
        if (from is null && to is null)
        {
            to = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
            from = to.Value.AddDays(-29);
        }

        if (from is not { } first || to is not { } last || last < first ||
            last.DayNumber - first.DayNumber >= 366 || last == DateOnly.MaxValue)
        {
            throw new BusinessRuleException("Specify both dates, in order, for a period of at most 366 days.");
        }

        // UTC calendar days, inclusive in the API; exclusive upper bound in queries.
        var start = first.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var end = last.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var quotes = context.Quotes.AsNoTracking();
        if (storeId is { } store) quotes = quotes.Where(q => q.StoreId == store);
        if (operatorId is { } agent) quotes = quotes.Where(q => q.OperatorId == agent);
        if (!string.IsNullOrWhiteSpace(department)) quotes = quotes.Where(q => q.Department == department);
        if (sourceId is { } source) quotes = quotes.Where(q => q.Client.SourceId == source);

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
            .GroupBy(_ => 1)
            .Select(g => new { Count = g.Count(), Value = g.Sum(q => q.FinalPrice) })
            .FirstOrDefaultAsync(cancellationToken);

        // Only monthly aggregates, at most 13, are materialized. Fill empty months so the trend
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

        return new StatisticsDto(first, last, months.Sum(m => m.IssuedCount), months.Sum(m => m.IssuedValue),
            months.Sum(m => m.ConfirmedCount), months.Sum(m => m.ConfirmedValue),
            purchases?.Count ?? 0, purchases?.Value ?? 0m, months);
    }
}
