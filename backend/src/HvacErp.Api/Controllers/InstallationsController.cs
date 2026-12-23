using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using HvacErp.Api.Authorization;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>Scheduled installations for confirmed quotes (<c>/api/installations</c>), shown on the calendar with the repair visits (<c>/api/appointments</c>).</summary>
[ApiController]
[Authorize]
[Route("api/installations")]
public class InstallationsController(IInstallationService installations, IInstallationPdfService pdf) : ControllerBase
{
    /// <summary>
    /// One page of scheduled installations: <c>page</c> (from 1), <c>size</c> (1–100, default 25),
    /// <c>sort</c> (<c>date</c>, <c>client</c> or <c>store</c>, optionally <c>:asc</c> / <c>:desc</c>; default
    /// latest date first), <c>search</c> (client name or code, case-insensitive, or the quote number), and
    /// the filters <c>from</c> / <c>to</c> (days, inclusive), <c>hasReportPdf</c> and <c>storeId</c> (within
    /// the caller's stores). Returns the rows with the total matching across every page; 400 for a page
    /// or size out of range or a sort the list does not offer.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<InstallationListItemDto>>> List(
        [FromQuery] InstallationListQuery query, CancellationToken cancellationToken) =>
        Ok(await installations.ListAsync(query, cancellationToken));

    /// <summary>
    /// Replaced by <c>GET /api/appointments</c>, which also has the repair visits; kept for one release, for
    /// calendars opened before it. The installations from <paramref name="from"/> to <paramref name="to"/>
    /// inclusive, by date. Both are required; 400 when the window is reversed or longer than 93 days.
    /// </summary>
    [Obsolete("Use GET /api/appointments.")]
    [HttpGet("calendar")]
    public async Task<ActionResult<List<ScheduledInstallationDto>>> GetCalendar(
        [FromQuery, BindRequired] DateTime from, [FromQuery, BindRequired] DateTime to, CancellationToken cancellationToken) =>
        Ok(await installations.GetCalendarAsync(from, to, cancellationToken));

    /// <summary>Gets one scheduled installation.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ScheduledInstallationDto>> GetById(int id, CancellationToken cancellationToken) =>
        Ok(await installations.GetByIdAsync(id, cancellationToken));

    /// <summary>
    /// Schedules the installation of a confirmed quote (one per quote, not in the past) and broadcasts it to calendar
    /// viewers. 409 with <c>conflicts</c> when someone of the crew is not free at that time, or it is a day off; the same
    /// request with <c>acceptConflicts</c> books them anyway.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<ScheduledInstallationDto>(StatusCodes.Status201Created)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ScheduledInstallationDto>> Create(UpsertScheduledInstallationRequest request, CancellationToken cancellationToken)
    {
        var created = await installations.CreateAsync(request, cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, created);
    }

    /// <summary>
    /// Edits date, time band, crew, notes and floor-plan sketch of a scheduled installation. 409 with
    /// <c>conflicts</c> as when scheduling one, if it moves or someone joins the crew.
    /// </summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<ScheduledInstallationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ScheduledInstallationDto>> Update(int id, UpsertScheduledInstallationRequest request, CancellationToken cancellationToken) =>
        Ok(await installations.UpdateAsync(id, request, cancellationToken));

    /// <summary>
    /// Replaced by <c>PATCH /api/appointments/{id}/schedule</c>; kept for one release, for calendars opened before it.
    /// Drag-and-drop reschedule from the shared calendar (date / slot / crew). 409 if another user moved it first, or,
    /// with <c>conflicts</c>, when someone of the crew is not free at that time, or it is a day off (<c>acceptConflicts</c> goes ahead).
    /// </summary>
    [Obsolete("Use PATCH /api/appointments/{id}/schedule.")]
    [HttpPatch("{id:int}/schedule")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<ScheduledInstallationDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ScheduledInstallationDto>> Reschedule(int id, RescheduleInstallationRequest request, CancellationToken cancellationToken) =>
        Ok(await installations.RescheduleAsync(id, request, cancellationToken));

    /// <summary>Cancels a scheduled installation and broadcasts the removal.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await installations.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>A link to the installation's generated work order that works for a few minutes. 404 when none has been generated.</summary>
    [HttpGet("{id:int}/pdf-url")]
    public async Task<ActionResult<DocumentUrlDto>> GetPdfUrl(int id, CancellationToken cancellationToken) =>
        Ok(new DocumentUrlDto(await pdf.GetUrlAsync(id, cancellationToken)));

    /// <summary>Renders the field work order (with barcode) and stores it; returns a link to it that works for a few minutes.</summary>
    [HttpPost("{id:int}/pdf")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<ActionResult<InstallationPdfResponse>> GeneratePdf(int id, CancellationToken cancellationToken)
    {
        var url = await pdf.GenerateAndStoreAsync(id, cancellationToken);
        return Ok(new InstallationPdfResponse(url));
    }
}
