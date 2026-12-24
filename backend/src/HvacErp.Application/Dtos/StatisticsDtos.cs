namespace HvacErp.Application.Dtos;

/// <summary>Period sales metrics for the caller's stores.</summary>
/// <param name="PurchaseUnitsValue">The units on the quotes of <paramref name="PurchaseValue"/>, before rounding.</param>
/// <param name="PurchaseInstallationValue">The work on them, before rounding.</param>
/// <param name="Weeks">Every week with a day in the period, the empty ones too.</param>
public record StatisticsDto(
    DateOnly From,
    DateOnly To,
    int IssuedCount,
    decimal IssuedValue,
    int CohortConfirmedCount,
    decimal CohortConfirmedValue,
    int PurchaseCount,
    decimal PurchaseValue,
    decimal PurchaseUnitsValue,
    decimal PurchaseInstallationValue,
    List<StatisticsMonthDto> Months,
    List<StatisticsWeekDto> Weeks,
    SalesCycleDto Cycle);

/// <summary>What happened on the days of a week that are in the selected period.</summary>
/// <param name="Monday">Its first day, which may be before the period.</param>
/// <param name="IssuedCount">Quotes created.</param>
/// <param name="PurchaseCount">Quotes confirmed for the first time, whenever they were created.</param>
public record StatisticsWeekDto(DateOnly Monday, int IssuedCount, int PurchaseCount);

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

/// <summary>What the sales report can be broken down by.</summary>
public enum SalesDimension
{
    Agent,
    Store,
    Department,
    Source,
    Incentive,
    PriceRange,
    Brand,
    Unit,
    Refrigerant
}

/// <summary>The quotes created in the period by one dimension, the most sold first.</summary>
/// <param name="CountsUnits">True where the counts are units on the quotes (brand, unit, refrigerant), at their net list price; otherwise they are quotes, at their final price.</param>
/// <param name="HasMore">Whether rows beyond the first 50 were left out.</param>
public record SalesBreakdownDto(SalesDimension By, bool CountsUnits, List<SalesBreakdownRowDto> Rows, bool HasMore);

/// <summary>One agent, store, brand… and how much of what was quoted got a yes by the period's end.</summary>
/// <param name="Name">Its name, the department's code or the price range (<c>1000-2000</c>, from the first and below the second, <c>10000-</c> for the rest); null for the quotes without one.</param>
public record SalesBreakdownRowDto(string? Name, int IssuedCount, decimal IssuedValue, int ConfirmedCount, decimal ConfirmedValue);
