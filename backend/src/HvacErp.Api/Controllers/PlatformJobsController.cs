using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Jobs;

namespace HvacErp.Api.Controllers;

/// <summary>
/// The background jobs of the installation (<c>/api/platform/jobs</c>), for platform administrators:
/// they work for every company, and an error may name any of them.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.PlatformAdmin)]
[Route("api/platform/jobs")]
public class PlatformJobsController(IJobStatusService jobs) : ControllerBase
{
    /// <summary>
    /// Every background job by name, with when it last ran, how that ended (<c>Succeeded</c>, <c>Idle</c>:
    /// nothing to do, or <c>Failed</c> with the error) and when it is due again.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<JobStatusDto>>> GetList(CancellationToken cancellationToken) =>
        Ok(await jobs.ListAsync(cancellationToken));
}
