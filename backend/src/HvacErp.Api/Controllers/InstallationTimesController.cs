using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// How long the company's installations take (<c>/api/admin/installation-times</c>): the hours that estimate the
/// length of a new one. Admin of the current tenant only; the estimate of a quote is for everyone who can read it.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/admin/installation-times")]
public class InstallationTimesController(IInstallationTimesService times) : ControllerBase
{
    /// <summary>The company's hours; all zero when it has not entered any.</summary>
    [HttpGet]
    public async Task<ActionResult<InstallationTimesDto>> Get(CancellationToken cancellationToken) =>
        Ok(await times.GetAsync(cancellationToken));

    /// <summary>
    /// Sets the company's hours. Appointments already planned stay as they are. 400 for a negative figure, more
    /// than 100 hours for one piece of work, or a day of no hours or more than 24.
    /// </summary>
    [HttpPut]
    public async Task<ActionResult<InstallationTimesDto>> Update(InstallationTimesDto request, CancellationToken cancellationToken) =>
        Ok(await times.UpdateAsync(request, cancellationToken));
}
