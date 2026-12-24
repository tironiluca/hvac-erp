namespace HvacErp.Application.Dtos;

/// <summary>Period sales metrics for the caller's stores.</summary>
public record StatisticsDto(
    DateOnly From,
    DateOnly To,
    int IssuedCount,
    decimal IssuedValue,
    int CohortConfirmedCount,
    decimal CohortConfirmedValue,
    int PurchaseCount,
    decimal PurchaseValue,
    List<StatisticsMonthDto> Months,
    SalesCycleDto Cycle);

/// <summary>How quotes are won, with the report's filters.</summary>
/// <param name="ClosedCount">Quote numbers whose first yes falls in the period, whichever version or revision got it.</param>
/// <param name="MedianDays">Half of them took at most this many days from the first quote of the number to the yes; null without any.</param>
/// <param name="ClosedWithin7Days">Those that took at most 7 days.</param>
/// <param name="ClosedWithin30Days">Those that took at most 30 days.</param>
/// <param name="AverageRemakes">Versions and revisions made after the first quote and before the yes, on average; null without any yes.</param>
/// <param name="RecalledCount">Quotes created in the period whose client was called back by its end, before any yes.</param>
/// <param name="RecalledConfirmedCount">Those of them confirmed by the period's end.</param>
/// <param name="Open">Quotes a client can still say yes to, by age today (UTC) whatever the period: always the four ages, youngest first.</param>
public record SalesCycleDto(
    int ClosedCount,
    double? MedianDays,
    int ClosedWithin7Days,
    int ClosedWithin30Days,
    double? AverageRemakes,
    int RecalledCount,
    int RecalledConfirmedCount,
    List<OpenQuotesAgeDto> Open);

/// <summary>Open quotes created between two ages in days, both included; the oldest have no <paramref name="ToDays"/>.</summary>
public record OpenQuotesAgeDto(int FromDays, int? ToDays, int Count, decimal Value);

/// <summary>Quotes created in a UTC calendar month within the selected period, with their confirmations by the period end.</summary>
public record StatisticsMonthDto(
    int Year,
    int Month,
    int IssuedCount,
    decimal IssuedValue,
    int ConfirmedCount,
    decimal ConfirmedValue);
