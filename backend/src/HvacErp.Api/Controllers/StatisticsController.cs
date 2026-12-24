using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HvacErp.Api.Controllers;

/// <summary>Sales statistics for the caller's company and stores.</summary>
[ApiController]
[Authorize]
[Route("api/statistics")]
public class StatisticsController(IStatisticsService statistics, IOperationsStatisticsService operations) : ControllerBase
{
    /// <summary>
    /// Sales cohort, first-confirmation purchases and how quotes are won in an inclusive UTC date range of at most 366
    /// days, with the open quotes by age as of today.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<StatisticsDto>> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? storeId, [FromQuery] int? operatorId, [FromQuery] string? department,
        [FromQuery] int? sourceId, CancellationToken cancellationToken) =>
        Ok(await statistics.GetAsync(from, to, storeId, operatorId, department, sourceId, cancellationToken));

    /// <summary>
    /// The quotes created in the same period, with the same filters, by agent, store, department, client source,
    /// incentive, price range, brand, unit or refrigerant: how many were quoted and how many got a yes by its end, the most sold first, at most 50 rows.
    /// </summary>
    [HttpGet("breakdown")]
    public async Task<ActionResult<SalesBreakdownDto>> GetBreakdown([FromQuery] SalesDimension by, [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to, [FromQuery] int? storeId, [FromQuery] int? operatorId, [FromQuery] string? department,
        [FromQuery] int? sourceId, CancellationToken cancellationToken) =>
        Ok(await statistics.GetBreakdownAsync(by, from, to, storeId, operatorId, department, sourceId, cancellationToken));

    /// <summary>Records and curiosities of the same period and filters: the fastest yes, the best day, the power installed.</summary>
    [HttpGet("fun-facts")]
    public async Task<ActionResult<FunFactsDto>> GetFunFacts([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? storeId, [FromQuery] int? operatorId, [FromQuery] string? department, [FromQuery] int? sourceId,
        CancellationToken cancellationToken) =>
        Ok(await statistics.GetFunFactsAsync(from, to, storeId, operatorId, department, sourceId, cancellationToken));

    /// <summary>
    /// How the work goes in an inclusive UTC date range of at most 366 days: days from a yes to the installation, repairs
    /// opened and closed with the days they took, and the jobs done and not done.
    /// </summary>
    [HttpGet("operations")]
    public async Task<ActionResult<OperationsDto>> GetOperations([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? storeId, CancellationToken cancellationToken) =>
        Ok(await operations.GetAsync(from, to, storeId, cancellationToken));
}
