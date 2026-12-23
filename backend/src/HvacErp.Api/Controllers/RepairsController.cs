using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>Repairs and periodic revisions (<c>/api/repairs</c>): CRUD, status changes, appointments and the work-order PDF.</summary>
[ApiController]
[Authorize]
[Route("api/repairs")]
public class RepairsController(IRepairService repairs, IRepairPdfService pdf) : ControllerBase
{
    /// <summary>
    /// One page of repairs and revisions: <c>page</c> (from 1), <c>size</c> (1–100, default 25), <c>sort</c>
    /// (<c>insertedAt</c>, <c>type</c>, <c>client</c>, <c>brand</c>, <c>status</c>, <c>total</c> or
    /// <c>store</c>, optionally <c>:asc</c> / <c>:desc</c>; default newest first), <c>search</c> (client
    /// name or code, brand or description, case-insensitive, or the repair id), and the filters
    /// <c>clientId</c>, <c>status</c>, <c>type</c>, <c>urgent</c> and <c>storeId</c> (within the caller's
    /// stores). Returns the rows with the total matching across every page; 400 for a page or size out
    /// of range or a sort the list does not offer.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<RepairListItemDto>>> List([FromQuery] RepairListQuery query, CancellationToken cancellationToken) =>
        Ok(await repairs.ListAsync(query, cancellationToken));

    /// <summary>Gets the full repair with service lines, appointments and status history.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<RepairDetailDto>> GetById(int id, CancellationToken cancellationToken) =>
        Ok(await repairs.GetByIdAsync(id, cancellationToken));

    /// <summary>Creates a repair or revision (a revision is never urgent and always predisposed).</summary>
    [HttpPost]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<RepairDetailDto>> Create(UpsertRepairRequest request, CancellationToken cancellationToken)
    {
        var created = await repairs.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>Replaces the repair's content and service lines. 409 with <c>changed</c> when someone else edited it since the <c>RowVersion</c> sent.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<RepairDetailDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<StaleRecordProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RepairDetailDto>> Update(int id, UpsertRepairRequest request, CancellationToken cancellationToken) =>
        Ok(await repairs.UpdateAsync(id, request, cancellationToken));

    /// <summary>Moves the repair to another status and appends it to the history.</summary>
    [HttpPost("{id:int}/status")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> ChangeStatus(int id, ChangeRepairStatusRequest request, CancellationToken cancellationToken)
    {
        await repairs.ChangeStatusAsync(id, request, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Moves up to 500 repairs to one active status at once (the list's bulk action), appending a history event to each
    /// that changes; those already in it are counted as unchanged. All or nothing: 404 naming the ids the caller cannot
    /// see, 400 for no ids, too many or a status that is unknown or retired.
    /// </summary>
    [HttpPost("status")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<BulkStatusChangeResult>> ChangeStatuses(ChangeRepairStatusesRequest request, CancellationToken cancellationToken) =>
        Ok(await repairs.ChangeStatusesAsync(request, cancellationToken));

    /// <summary>
    /// Books an appointment for the repair, optionally assigned to an installer. 409 with <c>conflicts</c> when
    /// they are on a full-day installation that day; the same request with <c>acceptConflicts</c> books it anyway.
    /// </summary>
    [HttpPost("{id:int}/schedule")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<RepairScheduleEntryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RepairScheduleEntryDto>> AddScheduleEntry(int id, SaveRepairScheduleEntryRequest request, CancellationToken cancellationToken) =>
        Ok(await repairs.AddScheduleEntryAsync(id, request, cancellationToken));

    /// <summary>
    /// Changes the day, installer and notes of one of the repair's appointments. 404 when it is not this repair's;
    /// 409 with <c>conflicts</c> as when booking one, if the day or the installer changes.
    /// </summary>
    [HttpPut("{id:int}/schedule/{entryId:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<RepairScheduleEntryDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RepairScheduleEntryDto>> UpdateScheduleEntry(int id, int entryId, SaveRepairScheduleEntryRequest request, CancellationToken cancellationToken) =>
        Ok(await repairs.UpdateScheduleEntryAsync(id, entryId, request, cancellationToken));

    /// <summary>Removes one of the repair's appointments. 404 when it is not this repair's.</summary>
    [HttpDelete("{id:int}/schedule/{entryId:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> DeleteScheduleEntry(int id, int entryId, CancellationToken cancellationToken)
    {
        await repairs.DeleteScheduleEntryAsync(id, entryId, cancellationToken);
        return NoContent();
    }

    /// <summary>Deletes a repair and its child rows (lines, appointments, history). 400 once it has F-Gas records, which are kept.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await repairs.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>A link to the repair's generated work order that works for a few minutes. 404 when none has been generated.</summary>
    [HttpGet("{id:int}/pdf-url")]
    public async Task<ActionResult<DocumentUrlDto>> GetPdfUrl(int id, CancellationToken cancellationToken) =>
        Ok(new DocumentUrlDto(await pdf.GetUrlAsync(id, cancellationToken)));

    /// <summary>Renders the work-order PDF and stores it; returns a link to it that works for a few minutes.</summary>
    [HttpPost("{id:int}/pdf")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<RepairPdfResponse>> GeneratePdf(int id, CancellationToken cancellationToken)
    {
        var url = await pdf.GenerateAndStoreAsync(id, cancellationToken);
        return Ok(new RepairPdfResponse(url));
    }
}
