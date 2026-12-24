namespace HvacErp.Application.Common;

/// <summary>
/// The days a report is about: UTC calendar days, both included, at most 366; the last 30 when neither is given.
/// Queries compare with <see cref="Start"/> (included) and <see cref="End"/> (excluded).
/// </summary>
public readonly record struct ReportPeriod(DateOnly First, DateOnly Last)
{
    /// <summary>The first moment of the first day.</summary>
    public DateTime Start => First.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    /// <summary>The first moment after the last day.</summary>
    public DateTime End => Last.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);

    /// <summary>The period asked for. Refuses one date alone, dates out of order and a longer period.</summary>
    public static ReportPeriod Of(DateOnly? from, DateOnly? to, TimeProvider clock)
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

        return new ReportPeriod(first, last);
    }

    /// <summary>The middle of some durations in days, to one decimal; null without any.</summary>
    public static double? Median(IEnumerable<double> days)
    {
        var sorted = days.Order().ToList();
        return sorted.Count == 0 ? null : Math.Round((sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2, 1);
    }
}
