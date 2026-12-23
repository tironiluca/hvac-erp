using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Scheduling;

/// <summary>Appointments of every type in the one shape the calendar and its live updates use.</summary>
public static class CalendarAppointments
{
    /// <summary>The longest calendar window one request may load (a month grid is at most six weeks).</summary>
    public const int MaxDays = 93;

    /// <summary>Refuses a window that ends before it starts or is longer than <see cref="MaxDays"/>.</summary>
    public static void EnsureWindow(DateTime from, DateTime to)
    {
        if (to < from)
        {
            throw new BusinessRuleException("The calendar window ends before it starts.");
        }

        if ((to - from).TotalDays > MaxDays)
        {
            throw new BusinessRuleException($"The calendar window is at most {MaxDays} days.");
        }
    }

    /// <summary>The appointments as the calendar shows them, by day.</summary>
    public static async Task<List<AppointmentDto>> ToCalendarAsync(
        this IQueryable<Appointment> appointments, CancellationToken cancellationToken)
    {
        var rows = await appointments.AsNoTracking()
            .OrderBy(a => a.Date).ThenBy(a => a.Id)
            .Select(a => new
            {
                a.Id, a.StoreId, a.Date, a.Slot, a.HalfDays, a.Notes, a.ConcurrencyToken, a.Status, a.StatusReason, a.StatusAt,
                Quote = a is ScheduledInstallation
                    ? new
                    {
                        ((ScheduledInstallation)a).Quote.Id, ((ScheduledInstallation)a).Quote.Number,
                        ((ScheduledInstallation)a).Quote.Version, ((ScheduledInstallation)a).Quote.Revision,
                        Client = ((ScheduledInstallation)a).Quote.Client.FullName,
                        City = ((ScheduledInstallation)a).Quote.InstallationCity ?? ((ScheduledInstallation)a).Quote.Client.City,
                    }
                    : null,
                Repair = a is RepairScheduleEntry
                    ? new
                    {
                        Id = ((RepairScheduleEntry)a).RepairId, Client = ((RepairScheduleEntry)a).Repair.Client.FullName,
                        City = ((RepairScheduleEntry)a).Repair.Quote!.InstallationCity ?? ((RepairScheduleEntry)a).Repair.Client.City,
                    }
                    : null,
                Installers = a.Installers.OrderBy(i => i.Installer.Name).Select(i => new InstallerSummaryDto(i.InstallerId, i.Installer.Name)).ToList(),
            })
            .ToListAsync(cancellationToken);

        return rows.ConvertAll(a =>
        {
            (string Type, int? JobId, string? Reference, string? Client, string? City) job =
                a.Quote is { } q ? (AppointmentTypeCodes.Installation, q.Id, QuoteMappingExtensions.DisplayNumber(q.Number, q.Version, q.Revision), q.Client, q.City)
                : a.Repair is { } r ? (AppointmentTypeCodes.Repair, r.Id, $"#{r.Id}", r.Client, r.City)
                : (AppointmentTypeCodes.Block, null, null, null, null);
            return new AppointmentDto(
                a.Id, job.Type, a.StoreId, job.JobId, job.Reference, job.Client, job.City,
                a.Date, a.Slot, a.Notes, a.ConcurrencyToken.ToString(), a.Installers, a.HalfDays,
                a.Status, a.StatusReason, a.StatusAt);
        });
    }

    /// <summary>One appointment as the calendar shows it, for the caller and for everyone watching.</summary>
    public static async Task<AppointmentDto> GetCalendarAppointmentAsync(this IAppDbContext context, int id, CancellationToken cancellationToken) =>
        (await context.Appointments.Where(a => a.Id == id).ToCalendarAsync(cancellationToken)).SingleOrDefault()
        ?? throw new NotFoundException(nameof(Appointment), id);
}
