using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using HvacErp.Api.Authorization;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// The company's holidays and closures, and its installers' leave (<c>/api/days-off</c>). They count for every store
/// of the company; planning on them is a 409 with <c>conflicts</c>, like a double booking.
/// </summary>
[ApiController]
[Authorize]
[Route("api/days-off")]
public class DaysOffController(IDayOffService daysOff) : ControllerBase
{
    /// <summary>The entries as they were made, paged, by first day unless sorted otherwise.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<DayOffDto>>> List([FromQuery] DayOffQuery query, CancellationToken cancellationToken) =>
        Ok(await daysOff.ListAsync(query, cancellationToken));

    /// <summary>
    /// What is off from <paramref name="from"/> to <paramref name="to"/> inclusive, by day; a holiday of every year is
    /// there on its date in the years shown. Both are required; 400 when the window is reversed or longer than 93 days.
    /// </summary>
    [HttpGet("calendar")]
    public async Task<ActionResult<List<DayOffDto>>> GetCalendar(
        [FromQuery, BindRequired] DateTime from, [FromQuery, BindRequired] DateTime to, CancellationToken cancellationToken) =>
        Ok(await daysOff.GetCalendarAsync(from, to, cancellationToken));

    /// <summary>
    /// Enters a closure of the company, with its name, or an installer's leave, without a reason. 409 with
    /// <c>conflicts</c> when the installer is booked on those days (<c>acceptConflicts</c> goes ahead).
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<DayOffDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DayOffDto>> Create(SaveDayOffRequest request, CancellationToken cancellationToken) =>
        Ok(await daysOff.CreateAsync(request, cancellationToken));

    /// <summary>Changes days off. The same 400s and 409 as entering them.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<DayOffDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DayOffDto>> Update(int id, SaveDayOffRequest request, CancellationToken cancellationToken) =>
        Ok(await daysOff.UpdateAsync(id, request, cancellationToken));

    /// <summary>Removes days off: they can be planned on again.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await daysOff.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
