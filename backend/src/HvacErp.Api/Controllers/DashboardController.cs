using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>Home dashboard aggregates (<c>/api/dashboard</c>), readable by any signed-in user.</summary>
[ApiController]
[Authorize]
[Route("api/dashboard")]
public class DashboardController(IDashboardService dashboard) : ControllerBase
{
    /// <summary>
    /// Quote pipeline, open repairs by status, the week's installations from <paramref name="weekStart"/>
    /// (a local date-only value; defaults to the current week's Monday), recent activity, and the
    /// caller's own follow-ups due by <paramref name="today"/> (a local date-only value; defaults to
    /// today in UTC).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<DashboardDto>> Get(
        [FromQuery] DateTime? weekStart, [FromQuery] DateTime? today, CancellationToken cancellationToken) =>
        Ok(await dashboard.GetAsync(weekStart, today, cancellationToken));

    /// <summary>
    /// How much needs someone to step in, by kind, in the caller's stores: quotes without news for 30 days and nobody due
    /// to call, quotes with an overdue follow-up, installations and repairs with a visit whose day has passed without a
    /// result, and for an Admin orders that did not reach the ERP or have waited more than a day. Each count is what its
    /// list holds with <c>attention=</c> the same kind (<c>status=Failed</c> or <c>Stalled</c> for the orders).
    /// <paramref name="today"/> is the caller's calendar day (a date-only value; defaults to today in UTC).
    /// </summary>
    [HttpGet("attention")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<List<AttentionDto>>> GetAttention([FromQuery] DateTime? today, CancellationToken cancellationToken) =>
        Ok(await dashboard.GetAttentionAsync(today, cancellationToken));
}
