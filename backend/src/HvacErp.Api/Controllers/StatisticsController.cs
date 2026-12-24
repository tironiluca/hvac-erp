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
    /// <summary>
    /// Sales cohort, first-confirmation purchases and how quotes are won in an inclusive UTC date range of at most 366
    /// days, with the open quotes by age as of today.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<StatisticsDto>> Get([FromQuery] DateOnly? from, [FromQuery] DateOnly? to,
        [FromQuery] int? storeId, [FromQuery] int? operatorId, [FromQuery] string? department,
        [FromQuery] int? sourceId, CancellationToken cancellationToken) =>
        Ok(await statistics.GetAsync(from, to, storeId, operatorId, department, sourceId, cancellationToken));
}
