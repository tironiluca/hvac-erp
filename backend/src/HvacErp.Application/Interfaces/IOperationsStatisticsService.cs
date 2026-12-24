using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>How the work goes in a period, in the caller's stores; no customer rows returned.</summary>
public interface IOperationsStatisticsService
{
    /// <summary>The wait for an installation, repairs closed and jobs done, in a <see cref="Common.ReportPeriod"/>.</summary>
    Task<OperationsDto> GetAsync(DateOnly? from, DateOnly? to, int? storeId = null, CancellationToken cancellationToken = default);
}
