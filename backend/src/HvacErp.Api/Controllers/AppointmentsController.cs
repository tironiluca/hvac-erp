using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using HvacErp.Api.Authorization;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// The shared real-time calendar (<c>/api/appointments</c>): installations and repair visits together. They are
/// booked, edited and cancelled on their own job; here they are read and moved.
/// </summary>
[ApiController]
[Authorize]
[Route("api/appointments")]
public class AppointmentsController(IAppointmentService appointments) : ControllerBase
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
    /// Moves an appointment to another day, time band or people, as a drag on the calendar does. An installation
    /// needs a time band and cannot go into the past; a repair visit has a day only, and at most one installer.
    /// 409 when someone else changed it first, or, with <c>conflicts</c>, when someone is already booked at that
    /// time (<c>acceptConflicts</c> goes ahead).
    /// </summary>
    [HttpPatch("{id:int}/schedule")]
    [Authorize(Policy = Policies.SalesOrAdmin)]
    [ProducesResponseType<AppointmentDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ScheduleConflictProblem>(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<AppointmentDto>> Reschedule(int id, RescheduleAppointmentRequest request, CancellationToken cancellationToken) =>
        Ok(await appointments.RescheduleAsync(id, request, cancellationToken));
}
