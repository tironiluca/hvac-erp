using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Scheduling;

/// <summary>Something an installer is already booked for at the time asked.</summary>
/// <param name="Kind"><c>Installation</c> or <c>Repair</c> (a repair visit).</param>
/// <param name="Slot">The installation's time band; null for a repair visit, which has only a day.</param>
/// <param name="Reference">The quote number (<c>12/1</c>) or the repair (<c>#45</c>); null when it belongs to a store the caller is not working in.</param>
/// <param name="ClientName">Whose job it is; null like <paramref name="Reference"/>.</param>
/// <param name="OtherStoreName">The store it belongs to when that is not one the caller is working in.</param>
public sealed record ScheduleConflictDto(
    int InstallerId,
    string InstallerName,
    string Kind,
    DateTime Date,
    string? Slot,
    string? Reference,
    string? ClientName,
    string? OtherStoreName);

/// <summary>
/// The plan would book someone twice. A warning rather than a prohibition: the same request with
/// <c>acceptConflicts</c> goes through. Maps to HTTP 409 with the bookings in <c>conflicts</c>.
/// </summary>
public sealed class ScheduleConflictException(IReadOnlyList<ScheduleConflictDto> conflicts)
    : ConflictException($"Already booked at that time: {string.Join(", ", conflicts.Select(c => c.InstallerName).Distinct())}.")
{
    /// <summary>What stands in the way, by installer.</summary>
    public IReadOnlyList<ScheduleConflictDto> Conflicts => conflicts;
}

/// <summary>
/// Who is already booked. Two installations clash when they share the day and their time bands overlap
/// (a full day overlaps everything). A repair visit has a day but no time band, so it only clashes with a
/// full-day installation: it fits around a half day, and several visits in a day are normal.
/// </summary>
public static class ScheduleConflicts
{
    /// <summary>
    /// Throws <see cref="ScheduleConflictException"/> when one of <paramref name="installerIds"/> is already booked
    /// on the day of <paramref name="date"/> in a time band overlapping <paramref name="slot"/> (null: a repair visit).
    /// Call it inside <see cref="ExclusiveScope.FieldSchedule"/>, or two planners may each miss the other's booking.
    /// </summary>
    /// <param name="exceptInstallationId">The installation being planned, which does not clash with itself.</param>
    public static async Task EnsureFreeAsync(
        this IAppDbContext context, IReadOnlyCollection<int> installerIds, DateTime date, string? slot,
        int? exceptInstallationId, CancellationToken cancellationToken)
    {
        if (installerIds.Count == 0)
        {
            return;
        }

        var from = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
        var to = from.AddDays(1);
        var tenantId = context.Tenant.RequireTenantId();
        // Null: every time band.
        string[]? slots = slot switch
        {
            DaySlotCodes.FullDay => null,
            null => [DaySlotCodes.FullDay],
            _ => [slot, DaySlotCodes.FullDay],
        };

        // Without the filters, because someone who works for several stores can be booked in one the caller does
        // not see; the company is asked for by hand instead, and Hide leaves out what belongs to that store.
        var busy = await context.InstallationInstallers.IgnoreQueryFilters().AsNoTracking()
            .Where(i => i.TenantId == tenantId && installerIds.Contains(i.InstallerId)
                && i.ScheduledInstallationId != exceptInstallationId
                && i.ScheduledInstallation.Date >= from && i.ScheduledInstallation.Date < to)
            .Where(i => slots == null || slots.Contains(i.ScheduledInstallation.Slot))
            .Select(i => new Booking(
                i.InstallerId, i.Installer.Name, "Installation", i.ScheduledInstallation.Date, i.ScheduledInstallation.Slot,
                QuoteMappingExtensions.DisplayNumber(
                    i.ScheduledInstallation.Quote.Number, i.ScheduledInstallation.Quote.Version, i.ScheduledInstallation.Quote.Revision),
                i.ScheduledInstallation.Quote.Client.FullName, i.ScheduledInstallation.StoreId))
            .ToListAsync(cancellationToken);

        if (slot == DaySlotCodes.FullDay)
        {
            // The visits of a repair that is over no longer take anyone's time. No filters: as above.
            var over = context.RepairStatuses.Where(s => s.IsTerminal).Select(s => s.Code);
            busy.AddRange(await context.RepairScheduleEntries.IgnoreQueryFilters().AsNoTracking()
                .Where(v => v.TenantId == tenantId && v.InstallerId != null && installerIds.Contains(v.InstallerId.Value)
                    && v.Date >= from && v.Date < to && !over.Contains(v.Repair.Status))
                .Select(v => new Booking(
                    v.InstallerId!.Value, v.Installer!.Name, "Repair", v.Date, null, "#" + v.RepairId, v.Repair.Client.FullName, v.Repair.StoreId))
                .ToListAsync(cancellationToken));
        }

        if (busy.Count == 0)
        {
            return;
        }

        var stores = await context.Stores.AsNoTracking().ToDictionaryAsync(s => s.Id, s => s.Name, cancellationToken);
        throw new ScheduleConflictException(busy
            .OrderBy(b => b.InstallerName).ThenBy(b => b.Kind).ThenBy(b => b.Reference)
            .Select(b => context.Tenant.CanAccessStore(b.StoreId)
                ? new ScheduleConflictDto(b.InstallerId, b.InstallerName, b.Kind, b.Date, b.Slot, b.Reference, b.ClientName, null)
                : new ScheduleConflictDto(b.InstallerId, b.InstallerName, b.Kind, b.Date, b.Slot, null, null, stores.GetValueOrDefault(b.StoreId)))
            .ToList());
    }

    private sealed record Booking(
        int InstallerId, string InstallerName, string Kind, DateTime Date, string? Slot, string Reference, string ClientName, int StoreId);
}
