using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>Scoped sales statistics, with no customer rows returned.</summary>
public interface IStatisticsService
{
    Task<StatisticsDto> GetAsync(DateOnly? from, DateOnly? to, int? storeId = null, int? operatorId = null,
        string? department = null, int? sourceId = null, CancellationToken cancellationToken = default);
}
