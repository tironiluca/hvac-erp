using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// From when on something needs attention (<c>/api/admin/attention-limits</c>). Admin of the current tenant only; what
/// they make of the company's records is <c>GET /api/dashboard/attention</c>.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/admin/attention-limits")]
public class AttentionLimitsController(IAttentionLimitsService limits) : ControllerBase
{
    /// <summary>The company's limits; those every company starts with when it has set none.</summary>
    [HttpGet]
    public async Task<ActionResult<AttentionLimitsDto>> Get(CancellationToken cancellationToken) =>
        Ok(await limits.GetAsync(cancellationToken));

    /// <summary>
    /// Sets the company's limits. 400 for less than one, more than 730 days or 720 hours, or a quote that would stop
    /// counting before it is without news.
    /// </summary>
    [HttpPut]
    public async Task<ActionResult<AttentionLimitsDto>> Update(AttentionLimitsDto request, CancellationToken cancellationToken) =>
        Ok(await limits.UpdateAsync(request, cancellationToken));
}
