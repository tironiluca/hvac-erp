using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IAppointmentService"/>: reads every type together, hands a move to the service of its type.</summary>
public class AppointmentService(IAppDbContext context, IInstallationService installations, IRepairService repairs) : IAppointmentService
{
    public Task<List<AppointmentDto>> GetCalendarAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        CalendarAppointments.EnsureWindow(from, to);
        // Whole days: an older or imported visit may carry a time of day.
        var (start, end) = (from.Date, to.Date.AddDays(1));
        return context.Appointments.Where(a => a.Date >= start && a.Date < end).ToCalendarAsync(cancellationToken);
    }

    public async Task<AppointmentDto> RescheduleAsync(int id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        if (await context.RepairScheduleEntries.AnyAsync(v => v.Id == id, cancellationToken))
        {
            await repairs.RescheduleVisitAsync(id, request, cancellationToken);
        }
        else if (await context.ScheduledInstallations.AnyAsync(s => s.Id == id, cancellationToken))
        {
            await installations.RescheduleAsync(
                id,
                new RescheduleInstallationRequest(
                    request.Date, request.Slot ?? throw new BusinessRuleException("Choose the time of day of the installation."),
                    request.InstallerIds, request.RowVersion, request.AcceptConflicts),
                cancellationToken);
        }
        else
        {
            throw new NotFoundException(nameof(Appointment), id);
        }

        return await context.GetCalendarAppointmentAsync(id, cancellationToken);
    }
}
