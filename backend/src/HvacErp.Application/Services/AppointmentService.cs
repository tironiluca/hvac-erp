using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IAppointmentService"/>: reads every type together, hands a move to the service of its type.</summary>
public class AppointmentService(
    IAppDbContext context, IInstallationService installations, IRepairService repairs, ITimeBlockService blocks,
    ICurrentUser currentUser, ICalendarNotifier notifier, TimeProvider clock) : IAppointmentService
{
    public Task<List<AppointmentDto>> GetCalendarAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        CalendarAppointments.EnsureWindow(from, to);
        // Whole days: an older or imported visit may carry a time of day.
        var (start, end) = (from.Date, to.Date.AddDays(1));
        return context.Appointments.TakingDays(start, end).ToCalendarAsync(cancellationToken);
    }

    public async Task<PagedResult<UnscheduledJobDto>> ListUnscheduledAsync(UnscheduledJobQuery request, CancellationToken cancellationToken = default)
    {
        var jobs = UnscheduledJobs.Of(context, request.Type);
        if (request.SearchTerm is { } search)
        {
            var term = search.ToLower();
            var number = int.TryParse(search.TrimStart('#'), out var parsed) ? parsed : (int?)null;
            jobs = jobs.Where(j =>
                j.Number == number || j.ClientName.ToLower().Contains(term) || j.ClientCode.ToLower().Contains(term) ||
                (j.City != null && j.City.ToLower().Contains(term)));
        }

        var page = await jobs.ToPageAsync(request, UnscheduledJobs.Sort, j => j, cancellationToken);
        var estimates = await context.EstimateInstallationsAsync(
            page.Items.Where(j => j.Type == AppointmentTypeCodes.Installation).Select(j => j.JobId).ToList(), cancellationToken);
        return new PagedResult<UnscheduledJobDto>(
            page.Items.Select(j => new UnscheduledJobDto(
                j.Type, j.JobId, j.StoreId,
                j.Type == AppointmentTypeCodes.Repair ? $"#{j.JobId}" : QuoteMappingExtensions.DisplayNumber(j.Number, j.Version!.Value, j.Revision!.Value),
                j.ClientName, j.City, j.Urgent, j.Since, j.Description,
                j.Type == AppointmentTypeCodes.Installation ? estimates.GetValueOrDefault(j.JobId)?.HalfDays : null)).ToList(),
            page.Total, page.Page, page.Size);
    }

    public async Task<AppointmentDto> ScheduleAsync(ScheduleJobRequest request, CancellationToken cancellationToken = default)
    {
        var id = request.Type switch
        {
            AppointmentTypeCodes.Installation => (await installations.CreateAsync(
                new UpsertScheduledInstallationRequest(
                    request.JobId, request.Date, CrewPlan.RequiredSlot(request.Slot), request.Notes, request.InstallerIds,
                    AcceptConflicts: request.AcceptConflicts, HalfDays: request.HalfDays),
                cancellationToken)).Id,
            AppointmentTypeCodes.Repair when request.HalfDays is not null =>
                throw new BusinessRuleException("A repair visit has a time of day, not a length."),
            AppointmentTypeCodes.Repair => (await repairs.AddScheduleEntryAsync(
                request.JobId,
                new SaveRepairScheduleEntryRequest(
                    VisitPlan.InstallerOf(request.InstallerIds), request.Date, request.Notes, request.AcceptConflicts, request.Slot),
                cancellationToken)).Id,
            _ => throw UnscheduledJobs.Unknown(request.Type),
        };

        return await context.GetCalendarAppointmentAsync(id, cancellationToken);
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
                    request.Date, CrewPlan.RequiredSlot(request.Slot), request.InstallerIds, request.RowVersion, request.AcceptConflicts),
                cancellationToken);
        }
        else if (await context.TimeBlocks.AnyAsync(b => b.Id == id, cancellationToken))
        {
            await blocks.RescheduleAsync(id, request, cancellationToken);
        }
        else
        {
            throw new NotFoundException(nameof(Appointment), id);
        }

        return await context.GetCalendarAppointmentAsync(id, cancellationToken);
    }

    public async Task<AppointmentDto> SetStatusAsync(int id, SetAppointmentStatusRequest request, CancellationToken cancellationToken = default)
    {
        var appointment = await context.Appointments.Include(a => a.Installers).FirstOrDefaultAsync(a => a.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Appointment), id);
        appointment.EnsureUnchangedSince(request.RowVersion);

        var now = clock.GetUtcNow().UtcDateTime;
        var reason = CheckStatus(appointment, request, now);
        if (appointment.Status == request.Status && appointment.StatusReason == reason)
        {
            // Said twice, it keeps the time it was first said.
            return await context.GetCalendarAppointmentAsync(id, cancellationToken);
        }

        await using (var plan = await context.BeginPlanningAsync(cancellationToken))
        {
            // Not done freed its people, who may have been booked for something else since.
            if (appointment.Status == AppointmentStatusCodes.NotDone && request is { Status: not AppointmentStatusCodes.NotDone, AcceptConflicts: false })
            {
                await context.EnsureFreeAsync(
                    appointment.Installers.Select(i => i.InstallerId).ToList(), PlannedTime.Of(appointment),
                    visit: appointment is RepairScheduleEntry, appointment.Id, newTime: false, cancellationToken);
            }

            appointment.Reach(request.Status, reason, now);
            appointment.Touch(currentUser.Name);
            await context.SaveCalendarChangeAsync(cancellationToken);
            await plan.CommitAsync(cancellationToken);
        }

        var changed = await context.GetCalendarAppointmentAsync(id, cancellationToken);
        await notifier.AppointmentChangedAsync(changed, cancellationToken);
        return changed;
    }

    /// <summary>Refuses a status the appointment cannot have; returns the reason to keep with it.</summary>
    private static string? CheckStatus(Appointment appointment, SetAppointmentStatusRequest request, DateTime now)
    {
        if (appointment is TimeBlock)
        {
            throw new BusinessRuleException("Reserved time has no status.");
        }

        if (!AppointmentStatusCodes.All.Contains(request.Status))
        {
            throw new BusinessRuleException($"'{request.Status}' is not a status of an appointment. Statuses: {string.Join(", ", AppointmentStatusCodes.All)}.");
        }

        if (request.Status == AppointmentStatusCodes.NotDone)
        {
            return request.Reason?.Trim() switch
            {
                null or "" => throw new BusinessRuleException("Say why it was not done."),
                { Length: > Appointment.StatusReasonMaxLength } => throw new BusinessRuleException($"The reason is at most {Appointment.StatusReasonMaxLength} characters."),
                var reason => reason,
            };
        }

        // East of Greenwich the day begins before it does in UTC.
        if (request.Status != AppointmentStatusCodes.Planned && appointment.Date.Date > now.Date.AddDays(1))
        {
            throw new BusinessRuleException("It is planned for a later day. Move it to the day the work was done first.");
        }

        return null;
    }
}
