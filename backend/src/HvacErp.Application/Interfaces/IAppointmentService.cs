using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>The calendar: every type of appointment in one place, each moved under the rules of its own type.</summary>
public interface IAppointmentService
{
    /// <summary>
    /// The appointments from <paramref name="from"/> to <paramref name="to"/> inclusive, by day; the window is at
    /// most <see cref="Scheduling.CalendarAppointments.MaxDays"/> days (400 otherwise).
    /// </summary>
    Task<List<AppointmentDto>> GetCalendarAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default);

    /// <summary>The jobs to plan: confirmed quotes without an installation and open repairs without a visit.</summary>
    Task<PagedResult<UnscheduledJobDto>> ListUnscheduledAsync(UnscheduledJobQuery request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Plans the installation of a confirmed quote or a visit of a repair, under the rules of its type; refused
    /// when someone is not free at that time, or it is a day off unless the request accepts it.
    /// </summary>
    Task<AppointmentDto> ScheduleAsync(ScheduleJobRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves an appointment to another day, time band or people; refused when someone else changed it first, or
    /// when someone is not free at that time, or it is a day off unless the request accepts it.
    /// </summary>
    Task<AppointmentDto> RescheduleAsync(int id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Records how far an installation or a visit has come. What was not done says why, frees its people and puts its
    /// job back among those to schedule; work cannot have begun before its day.
    /// </summary>
    Task<AppointmentDto> SetStatusAsync(int id, SetAppointmentStatusRequest request, CancellationToken cancellationToken = default);
}
