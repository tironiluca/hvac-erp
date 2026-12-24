using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>Scoped sales statistics, with no customer rows returned.</summary>
public interface IStatisticsService
{
    /// <summary>Returns quote-cohort conversion and first-confirmation purchases for the caller's permitted stores and filters.</summary>
    Task<StatisticsDto> GetAsync(DateOnly? from, DateOnly? to, int? storeId = null, int? operatorId = null,
        string? department = null, int? sourceId = null, CancellationToken cancellationToken = default);

    /// <summary>The same cohort and filters, by one dimension.</summary>
    Task<SalesBreakdownDto> GetBreakdownAsync(SalesDimension by, DateOnly? from, DateOnly? to, int? storeId = null,
        int? operatorId = null, string? department = null, int? sourceId = null, CancellationToken cancellationToken = default);

    /// <summary>Records and curiosities of the same period and filters.</summary>
    Task<FunFactsDto> GetFunFactsAsync(DateOnly? from, DateOnly? to, int? storeId = null, int? operatorId = null,
        string? department = null, int? sourceId = null, CancellationToken cancellationToken = default);
}
