using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Scheduling;

/// <summary>What is in the way at the time asked: something an installer is booked for, their leave, or a day the company is closed.</summary>
/// <param name="InstallerId">Who is not free; null for a <c>Holiday</c>, which is everyone's.</param>
/// <param name="Kind">
/// <c>Installation</c>, <c>Repair</c> (a repair visit), <c>Block</c> (time reserved without a job), <c>Leave</c> or <c>Holiday</c>.
/// </param>
/// <param name="Date">Its first day.</param>
/// <param name="Slot">The time band it starts in; null for a repair visit some time that day.</param>
/// <param name="Reference">The quote number (<c>12/1</c>), the repair (<c>#45</c>) what the time is reserved for or the name of the holiday; null for leave, and when it belongs to a store the caller is not working in.</param>
/// <param name="ClientName">Whose job it is; null like <paramref name="Reference"/>, and for what is no job.</param>
/// <param name="OtherStoreName">The store it belongs to when that is not one the caller is working in.</param>
/// <param name="HalfDays">How long it lasts, when it goes on past its first time band.</param>
public sealed record ScheduleConflictDto(
    int? InstallerId,
    string? InstallerName,
    string Kind,
    DateTime Date,
    string? Slot,
    string? Reference,
    string? ClientName,
    string? OtherStoreName,
    int? HalfDays = null);

/// <summary>
/// The plan would book someone twice, or on a day off. A warning rather than a prohibition: the same request with
/// <c>acceptConflicts</c> goes through. Maps to HTTP 409 with what is in the way in <c>conflicts</c>.
/// </summary>
public sealed class ScheduleConflictException(IReadOnlyList<ScheduleConflictDto> conflicts)
    : ConflictException($"Not free at that time: {string.Join(", ", conflicts.Select(c => c.InstallerName ?? c.Reference).Distinct())}.")
{
    /// <summary>What stands in the way: closed days first, then by installer.</summary>
    public IReadOnlyList<ScheduleConflictDto> Conflicts => conflicts;
}

/// <summary>
/// Who is not free. Two appointments clash when on some day their time bands overlap; a full day overlaps
/// everything. A repair visit without a time band therefore only clashes with a full day: it fits around a half
/// day. Several visits in the same half of a day are normal and never clash. What was not done takes nobody's time.
/// Days off are in the way like an appointment of that time.
/// </summary>
public static class ScheduleConflicts
{
    /// <summary>The kind of a conflict with an installer's leave.</summary>
    public const string LeaveKind = "Leave";

    /// <summary>The kind of a conflict with a day the company is closed.</summary>
    public const string HolidayKind = "Holiday";

    /// <summary>
    /// Throws <see cref="ScheduleConflictException"/> when one of <paramref name="installerIds"/> is already booked
    /// or on leave at the time of <paramref name="when"/>, or the company is closed then.
    /// Call it inside <see cref="ExclusiveScope.FieldSchedule"/>, or two planners may each miss the other's booking.
    /// </summary>
    /// <param name="visit">Whether what is planned is a repair visit.</param>
    /// <param name="exceptAppointmentId">The appointment being planned, which does not clash with itself.</param>
    /// <param name="newTime">Whether the time is new too; when only people are, nobody asks again about a closed day.</param>
    public static async Task EnsureFreeAsync(
        this IAppDbContext context, IReadOnlyCollection<int> installerIds, PlannedTime when, bool visit,
        int exceptAppointmentId, bool newTime, CancellationToken cancellationToken)
    {
        var off = installerIds.Count > 0 || newTime ? await context.GetDaysOffAsync(when.Date, when.LastDay, installerIds, cancellationToken) : [];
        Refuse([
            .. off.Where(d => (newTime || d.InstallerId is not null) && Clash(when, DaysOff.TimeOf(d.FirstDay, d.LastDay, d.Slot), bothVisits: false)).Select(ToConflict),
            .. await context.GetBookingsAsync(installerIds, when, visit, exceptAppointmentId, cancellationToken),
        ]);
    }

    /// <summary>
    /// Throws <see cref="ScheduleConflictException"/> when one of <paramref name="installerIds"/>, who will be away,
    /// is booked at the time of <paramref name="when"/>. Call it as <see cref="EnsureFreeAsync"/>.
    /// </summary>
    public static async Task EnsureNotBookedAsync(
        this IAppDbContext context, IReadOnlyCollection<int> installerIds, PlannedTime when, CancellationToken cancellationToken) =>
        Refuse(await context.GetBookingsAsync(installerIds, when, visit: false, exceptAppointmentId: 0, cancellationToken));

    private static void Refuse(List<ScheduleConflictDto> conflicts)
    {
        if (conflicts.Count > 0)
        {
            throw new ScheduleConflictException(conflicts
                .OrderBy(c => c.InstallerId is not null).ThenBy(c => c.InstallerName).ThenBy(c => c.Kind).ThenBy(c => c.Reference).ThenBy(c => c.Date)
                .ToList());
        }
    }

    private static ScheduleConflictDto ToConflict(DayOffDto off)
    {
        var time = DaysOff.TimeOf(off.FirstDay, off.LastDay, off.Slot);
        return new ScheduleConflictDto(
            off.InstallerId, off.InstallerName, off.InstallerId is null ? HolidayKind : LeaveKind, time.Date, time.Slot,
            off.Name, ClientName: null, OtherStoreName: null, time.HalfDays);
    }

    /// <summary>What <paramref name="installerIds"/> are booked for at that time.</summary>
    private static async Task<List<ScheduleConflictDto>> GetBookingsAsync(
        this IAppDbContext context, IReadOnlyCollection<int> installerIds, PlannedTime when, bool visit,
        int exceptAppointmentId, CancellationToken cancellationToken)
    {
        if (installerIds.Count == 0)
        {
            return [];
        }

        var from = DateTime.SpecifyKind(when.Date.Date, DateTimeKind.Utc);
        var to = DateTime.SpecifyKind(when.LastDay.AddDays(1), DateTimeKind.Utc);
        var tenantId = context.Tenant.RequireTenantId();
        // The visits of a repair that is over no longer take anyone's time.
        var over = context.RepairStatuses.Where(s => s.IsTerminal).Select(s => s.Code);

        // Without the filters, because someone who works for several stores can be booked in one the caller does
        // not see; the company is asked for by hand instead, and what belongs to that store is left out below.
        var sameDays = await context.Appointments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Id != exceptAppointmentId && a.Status != AppointmentStatusCodes.NotDone)
            .TakingDays(from, to)
            .Where(a => !(a is RepairScheduleEntry) || !over.Contains(((RepairScheduleEntry)a).Repair.Status))
            .SelectMany(a => a.Installers.Where(i => installerIds.Contains(i.InstallerId)), (a, i) => new
            {
                i.InstallerId, InstallerName = i.Installer.Name, a.Date, a.Slot, a.HalfDays, a.StoreId, a.Notes,
                Quote = a is ScheduledInstallation
                    ? new
                    {
                        ((ScheduledInstallation)a).Quote.Number, ((ScheduledInstallation)a).Quote.Version,
                        ((ScheduledInstallation)a).Quote.Revision, Client = ((ScheduledInstallation)a).Quote.Client.FullName,
                    }
                    : null,
                Repair = a is RepairScheduleEntry
                    ? new { Id = ((RepairScheduleEntry)a).RepairId, Client = ((RepairScheduleEntry)a).Repair.Client.FullName }
                    : null,
            })
            .ToListAsync(cancellationToken);
        var busy = sameDays.FindAll(b => Clash(when, new PlannedTime(b.Date, b.Slot, b.HalfDays), bothVisits: visit && b.Repair is not null));
        if (busy.Count == 0)
        {
            return [];
        }

        var stores = await context.Stores.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        return busy.ConvertAll(b =>
        {
            var here = context.Tenant.CanAccessStore(b.StoreId);
            (string Kind, string? Reference, string? Client) work =
                b.Quote is { } q ? (AppointmentTypeCodes.Installation, QuoteMappingExtensions.DisplayNumber(q.Number, q.Version, q.Revision), q.Client)
                : b.Repair is { } r ? (AppointmentTypeCodes.Repair, $"#{r.Id}", r.Client)
                : (AppointmentTypeCodes.Block, b.Notes, null);
            return new ScheduleConflictDto(
                b.InstallerId, b.InstallerName, work.Kind, b.Date, b.Slot,
                here ? work.Reference : null, here ? work.Client : null, here ? null : stores.GetValueOrDefault(b.StoreId), b.HalfDays);
        });
    }

    private static bool Clash(PlannedTime one, PlannedTime other, bool bothVisits) =>
        one.Days().Join(other.Days(), a => a.Day, b => b.Day, (a, b) => (One: a.Slot, Other: b.Slot))
            .Any(day => day.One == DaySlotCodes.FullDay || day.Other == DaySlotCodes.FullDay
                || (!bothVisits && day.One is not null && day.One == day.Other));
}
