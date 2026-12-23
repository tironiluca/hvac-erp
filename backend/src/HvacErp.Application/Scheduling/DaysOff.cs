using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Scheduling;

/// <summary>The days off on the calendar's days, a holiday of every year on its date in each of them.</summary>
internal static class DaysOff
{
    /// <summary>The entry as it was made.</summary>
    public static readonly Expression<Func<DayOff, DayOffDto>> ToDto = d => new DayOffDto(
        d.Id, d.InstallerId, d.Installer == null ? null : d.Installer.Name, d.Name, d.FirstDay, d.LastDay, d.Slot, d.EveryYear);

    /// <summary>
    /// What is off from <paramref name="from"/> to <paramref name="to"/> inclusive, by day: closures of the company,
    /// and the leave of <paramref name="installerIds"/> (null: everyone's).
    /// </summary>
    public static async Task<List<DayOffDto>> GetDaysOffAsync(
        this IAppDbContext context, DateTime from, DateTime to, IReadOnlyCollection<int>? installerIds, CancellationToken cancellationToken)
    {
        var (first, last) = (Day(from), Day(to));
        var query = context.DaysOff.AsNoTracking().Where(d => d.FirstDay <= last && (d.EveryYear || d.LastDay >= first));
        if (installerIds is not null)
        {
            query = query.Where(d => d.InstallerId == null || installerIds.Contains(d.InstallerId.Value));
        }

        var entries = await query.Select(ToDto).ToListAsync(cancellationToken);
        return entries.SelectMany(d => In(d, first, last))
            .OrderBy(d => d.FirstDay).ThenBy(d => d.InstallerId is not null).ThenBy(d => d.InstallerName ?? d.Name).ThenBy(d => d.Id)
            .ToList();
    }

    /// <summary>The time it takes, as an appointment would.</summary>
    public static PlannedTime TimeOf(DateTime firstDay, DateTime lastDay, string? slot)
    {
        var days = (lastDay.Date - firstDay.Date).Days + 1;
        return new PlannedTime(firstDay, slot ?? DaySlotCodes.FullDay, days > 1 ? days * 2 : null);
    }

    /// <summary>A calendar day as it is stored: midnight UTC, whatever the kind it was sent with.</summary>
    public static DateTime Day(DateTime date) => DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);

    /// <summary>The entry on the days it falls on in the window; the year before may reach into it.</summary>
    private static IEnumerable<DayOffDto> In(DayOffDto entry, DateTime from, DateTime to)
    {
        if (!entry.EveryYear)
        {
            return [entry];
        }

        var earliest = Math.Max(entry.FirstDay.Year, from.Year - 1);
        return Enumerable.Range(earliest, Math.Max(0, to.Year - earliest + 1))
            .Select(year => entry.FirstDay.AddYears(year - entry.FirstDay.Year))
            .Select(first => entry with { FirstDay = first, LastDay = first + (entry.LastDay - entry.FirstDay) })
            .Where(d => d.FirstDay <= to && d.LastDay >= from);
    }
}
