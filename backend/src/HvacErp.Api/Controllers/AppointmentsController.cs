using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using HvacErp.Api.Authorization;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// The shared real-time calendar (<c>/api/appointments</c>): installations, repair visits and reserved time together,
/// and the jobs still to plan. Here they are read, planned and moved; an installation or a visit is edited and
/// cancelled on its own job, reserved time under <c>blocks</c>.
/// </summary>
[ApiController]
[Authorize]
[Route("api/appointments")]
public class AppointmentsController(IAppointmentService appointments, ITimeBlockService blocks) : ControllerBase
{
    /// <summary>
    /// The appointments from <paramref name="from"/> to <paramref name="to"/> inclusive, by day, with everything the
    /// calendar shows. Both are required; 400 when the window is reversed or longer than 93 days.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<AppointmentDto>>> GetCalendar(
        [FromQuery, BindRequired] DateTime from, [FromQuery, BindRequired] DateTime to, CancellationToken cancellationToken) =>
        Ok(await appointments.GetCalendarAsync(from, to, cancellationToken));

    /// <summary>
    /// The work nobody has planned yet, paged: confirmed quotes without an installation, and open repairs without a
    /// visit. An appointment that was not done does not count, so its job is here again. Urgent ones first, then those waiting longest;
    /// <c>sort=city</c> goes city by city, each in that order, and those without a city last.
    /// </summary>
    [HttpGet("unscheduled")]
    public async Task<ActionResult<PagedResult<UnscheduledJobDto>>> ListUnscheduled([FromQuery] UnscheduledJobQuery query, CancellationToken cancellationToken) =>
        Ok(await appointments.ListUnscheduledAsync(query, cancellationToken));

    /// <summary>
    /// Plans a job: the installation of a confirmed quote (a time band, not in the past, one per quote) or a visit of
    /// a repair (a time band or only a day, at most one installer). 409 with <c>conflicts</c> when someone is not
    /// free at that time, or it is a day off (<c>acceptConflicts</c> goes ahead).
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AppointmentDto>> Schedule(ScheduleJobRequest request, CancellationToken cancellationToken) =>
        Ok(await appointments.ScheduleAsync(request, cancellationToken));

    /// <summary>
    /// Moves an appointment to another day, time band or people, as a drag on the calendar does. An installation
    /// needs a time band and cannot go into the past; a repair visit may do without a time band and has at most one
    /// installer; reserved time needs both a time band and someone.
    /// 409 when someone else changed it first, or, with <c>conflicts</c>, when someone is not free at that
    /// time, or it is a day off (<c>acceptConflicts</c> goes ahead).
    /// </summary>
    [HttpPatch("{id:int}/schedule")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AppointmentDto>> Reschedule(int id, RescheduleAppointmentRequest request, CancellationToken cancellationToken) =>
        Ok(await appointments.RescheduleAsync(id, request, cancellationToken));

    /// <summary>
    /// Records how far an installation or a repair visit has come: planned, on the way, in progress, done, or not done
    /// with a reason. Not done frees its people and puts the job back among those to schedule. 400 for reserved time and
    /// for work begun or done before its day; 409 when someone else changed it first, or, with <c>conflicts</c>, when
    /// not done is taken back and someone was booked at that time since (<c>acceptConflicts</c> goes ahead).
    /// </summary>
    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AppointmentDto>> SetStatus(int id, SetAppointmentStatusRequest request, CancellationToken cancellationToken) =>
        Ok(await appointments.SetStatusAsync(id, request, cancellationToken));

    /// <summary>
    /// Reserves someone's time without a job, in the store selected. 409 with <c>conflicts</c> when someone is not
    /// free at that time, or it is a day off (<c>acceptConflicts</c> goes ahead).
    /// </summary>
    [HttpPost("blocks")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AppointmentDto>> CreateBlock(SaveTimeBlockRequest request, CancellationToken cancellationToken) =>
        Ok(await blocks.CreateAsync(request, cancellationToken));

    /// <summary>
    /// Changes what reserved time is for, when or whose. 409 when someone else changed it first (<c>rowVersion</c>), or,
    /// with <c>conflicts</c>, when someone is not free at that time, or it is a day off (<c>acceptConflicts</c> goes ahead).
    /// </summary>
    [HttpPut("blocks/{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AppointmentDto>> UpdateBlock(int id, SaveTimeBlockRequest request, CancellationToken cancellationToken) =>
        Ok(await blocks.UpdateAsync(id, request, cancellationToken));

    /// <summary>Gives reserved time back.</summary>
    [HttpDelete("blocks/{id:int}")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    public async Task<IActionResult> DeleteBlock(int id, CancellationToken cancellationToken)
    {
        await blocks.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
