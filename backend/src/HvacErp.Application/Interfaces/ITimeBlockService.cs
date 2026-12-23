using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>
/// Time reserved without a job. It takes its installers' time as an installation does, may already have begun, and
/// everyone with the calendar open hears of a change.
/// </summary>
public interface ITimeBlockService
{
    /// <summary>
    /// Reserves time in the store the caller has selected; refused when someone is already booked then unless the
    /// request accepts it.
    /// </summary>
    Task<AppointmentDto> CreateAsync(SaveTimeBlockRequest request, CancellationToken cancellationToken = default);

    /// <summary>Changes what, when or who; refused when someone else changed it first.</summary>
    Task<AppointmentDto> UpdateAsync(int id, SaveTimeBlockRequest request, CancellationToken cancellationToken = default);

    /// <summary>Moves it to another day, time band or people, keeping its length and what it is for.</summary>
    Task<AppointmentDto> RescheduleAsync(int id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default);

    /// <summary>Gives the time back.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);
}
