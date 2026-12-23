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

    /// <summary>
    /// Moves an appointment to another day, time band or people; refused when someone else changed it first, or
    /// when someone is already booked at that time unless the request accepts it.
    /// </summary>
    Task<AppointmentDto> RescheduleAsync(int id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default);
}
