using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Api.Modules;
using HvacErp.Application.Erp;
using HvacErp.Application.Modules;

namespace HvacErp.Api.Controllers;

/// <summary>
/// The orders sent to the main ERP (<c>/api/erp-exports</c>), for an Admin: what failed, what is
/// waiting, what went through, and putting failed ones back in the queue. One quote's export is on
/// the quote itself (<c>/api/quotes/{id}/erp-export</c>).
/// </summary>
[ApiController]
[RequiresModule(AppModules.Erp)]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/erp-exports")]
public class ErpExportsController(IErpExportService exports) : ControllerBase
{
    /// <summary>
    /// The exports of the stores in the request, in one state (<c>Failed</c>, <c>Pending</c>,
    /// <c>Sent</c>, or <c>Stalled</c>: pending for more than a day) or all, most recently queued first,
    /// with the count per state. 400 for an unknown state.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<ErpExportListDto>> GetList([FromQuery] string? status, CancellationToken cancellationToken) =>
        Ok(await exports.GetListAsync(status, cancellationToken));

    /// <summary>
    /// Puts the failed exports of these quotes back in the queue from the first attempt; the worker
    /// sends them on its next run. Others are left as they are. 400 for more than the list's limit.
    /// </summary>
    [HttpPost("retry")]
    public async Task<ActionResult<RetryErpExportsResultDto>> Retry(RetryErpExportsRequest request, CancellationToken cancellationToken) =>
        Ok(await exports.RetryAsync(request.QuoteIds ?? [], cancellationToken));
}
