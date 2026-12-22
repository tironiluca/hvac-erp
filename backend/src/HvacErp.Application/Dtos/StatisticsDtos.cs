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
    List<StatisticsMonthDto> Months);

/// <summary>Quotes created in a UTC calendar month within the selected period, with their confirmations by the period end.</summary>
public record StatisticsMonthDto(
    int Year,
    int Month,
    int IssuedCount,
    decimal IssuedValue,
    int ConfirmedCount,
    decimal ConfirmedValue);
