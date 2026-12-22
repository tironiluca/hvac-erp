using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HvacErp.Api.Controllers;

/// <summary>Sales statistics for the caller's company and stores.</summary>
[ApiController]
[Authorize]
[Route("api/statistics")]
public class StatisticsController(IStatisticsService statistics) : ControllerBase
{
    /// <summary>Sales cohort and first-confirmation purchases in an inclusive UTC date range of at most 366 days.</summary>
    [HttpGet]
    public async Task<ActionResult<StatisticsDto>> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? storeId, [FromQuery] int? operatorId, [FromQuery] string? department,
        [FromQuery] int? sourceId, CancellationToken cancellationToken) =>
        Ok(await statistics.GetAsync(from, to, storeId, operatorId, department, sourceId, cancellationToken));
}
