using Microsoft.AspNetCore.SignalR;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Enums;

namespace HvacErp.Api.Hubs;

/// <summary><see cref="ICalendarNotifier"/> over the SignalR <see cref="CalendarHub"/>, one group per store.</summary>
public sealed class CalendarNotifier(IHubContext<CalendarHub, ICalendarClient> hub) : ICalendarNotifier
{
    /// <inheritdoc />
    public async Task AppointmentChangedAsync(AppointmentDto appointment, CancellationToken cancellationToken = default)
    {
        var viewers = hub.Clients.Group(CalendarGroups.Store(appointment.StoreId));
        await viewers.AppointmentChanged(appointment);
        if (appointment.Type == AppointmentTypeCodes.Installation)
        {
            await viewers.InstallationChanged(new ScheduledInstallationDto(
                appointment.Id, appointment.StoreId, appointment.JobId!.Value, appointment.Reference!, appointment.ClientName!, appointment.City,
                appointment.Date, appointment.Slot!, appointment.Notes, HasReportPdf: false, appointment.RowVersion,
                UpdatedAt: null, UpdatedBy: null, appointment.Installers, FloorPlanSketch: null, appointment.HalfDays,
                appointment.Status, appointment.StatusReason, appointment.StatusAt));
        }
    }

    /// <inheritdoc />
    public async Task AppointmentDeletedAsync(int appointmentId, int storeId, CancellationToken cancellationToken = default)
    {
        var viewers = hub.Clients.Group(CalendarGroups.Store(storeId));
        await viewers.AppointmentDeleted(appointmentId);
        await viewers.InstallationDeleted(appointmentId);
    }
}
