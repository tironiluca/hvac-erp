using HvacErp.Application.Dtos;

namespace HvacErp.Application.Common;

/// <summary>
/// Tells the clients watching the shared real-time calendar that an appointment changed: those of its
/// store, never another store's or tenant's. Implemented in the API layer over a SignalR hub. Application
/// services call this after a successful save, so one person moving an appointment updates everyone
/// else's view without a refresh.
/// </summary>
public interface ICalendarNotifier
{
    /// <summary>Broadcasts a created / edited / moved appointment.</summary>
    Task AppointmentChangedAsync(AppointmentDto appointment, CancellationToken cancellationToken = default);

    /// <summary>Broadcasts a cancelled appointment to the viewers of <paramref name="storeId"/>.</summary>
    Task AppointmentDeletedAsync(int appointmentId, int storeId, CancellationToken cancellationToken = default);
}
