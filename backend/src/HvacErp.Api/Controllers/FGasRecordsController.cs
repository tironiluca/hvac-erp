using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Api.Modules;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Modules;

namespace HvacErp.Api.Controllers;

/// <summary>F-Gas refrigerant-handling records attached to a quote or a repair (<c>/api/fgas-records</c>).</summary>
[ApiController]
[RequiresModule(AppModules.FGas)]
[Authorize]
[Route("api/fgas-records")]
public class FGasRecordsController(IFGasRecordService fgasRecords) : ControllerBase
{
    /// <summary>Lists the F-Gas records of exactly one quote (<paramref name="quoteId"/>) or repair (<paramref name="repairId"/>).</summary>
    [HttpGet]
    public async Task<ActionResult<List<FGasRecordDto>>> GetList([FromQuery] int? quoteId, [FromQuery] int? repairId, CancellationToken cancellationToken)
    {
        if (quoteId is null == repairId is null)
        {
            return BadRequest("Specify exactly one of quoteId or repairId.");
        }

        var records = quoteId is { } q
            ? await fgasRecords.GetForQuoteAsync(q, cancellationToken)
            : await fgasRecords.GetForRepairAsync(repairId!.Value, cancellationToken);

        return Ok(records);
    }

    /// <summary>
    /// One page of the F-Gas register, the records of every quote and repair the caller sees: <c>page</c>
    /// (from 1), <c>size</c> (1–100, default 25), <c>sort</c> (<c>recordedAt</c>, <c>client</c>, <c>gas</c>,
    /// <c>kilograms</c>, <c>co2</c> or <c>store</c>, optionally <c>:asc</c> / <c>:desc</c>; default newest first),
    /// <c>search</c> (client name or code, gas, quote or repair number), and the filters <c>from</c>
    /// (inclusive) / <c>to</c> (exclusive), <c>gasType</c>, <c>type</c>, <c>technicianId</c>, <c>voided</c> and <c>storeId</c>
    /// (within the caller's stores). Returns the rows with the total matching across every page; 400 for a page or size
    /// out of range or a sort the list does not offer.
    /// </summary>
    [HttpGet("register")]
    public async Task<ActionResult<PagedResult<FGasRegisterItemDto>>> GetRegister(
        [FromQuery] FGasRegisterQuery query, CancellationToken cancellationToken) =>
        Ok(await fgasRecords.ListRegisterAsync(query, cancellationToken));

    /// <summary>
    /// The register's kilograms per gas, most first, over the same <c>search</c> and filters as the list
    /// except <c>gasType</c> and <c>voided</c>, without the voided records; paging and sort are ignored.
    /// </summary>
    [HttpGet("register/totals")]
    public async Task<ActionResult<List<FGasTotalDto>>> GetRegisterTotals(
        [FromQuery] FGasRegisterQuery query, CancellationToken cancellationToken) =>
        Ok(await fgasRecords.GetRegisterTotalsAsync(query, cancellationToken));

    /// <summary>Appends an F-Gas record to a quote or a repair (exactly one parent).</summary>
    [HttpPost]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<FGasRecordDto>> Create(UpsertFGasRecordRequest request, CancellationToken cancellationToken)
    {
        var created = await fgasRecords.CreateAsync(request, cancellationToken);
        return Ok(created);
    }

    /// <summary>
    /// Voids an F-Gas record made in error, with the reason. Records are never changed or deleted: a voided
    /// one stays in every list, marked with who voided it, when and why, and no longer counts towards the
    /// kilograms. 409 when it is already voided.
    /// </summary>
    [HttpPost("{id:int}/void")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<FGasRecordDto>> Void(int id, VoidFGasRecordRequest request, CancellationToken cancellationToken) =>
        Ok(await fgasRecords.VoidAsync(id, request, cancellationToken));
}
