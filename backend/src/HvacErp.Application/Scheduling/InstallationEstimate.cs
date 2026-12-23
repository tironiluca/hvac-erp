using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Scheduling;

/// <summary>How long a crew takes to install a quote.</summary>
/// <param name="HalfDays">In half-days of the calendar, begun ones counted whole.</param>
internal sealed record InstallationEstimate(decimal Hours, int HalfDays)
{
    /// <summary>The estimate of <paramref name="hours"/> of work for a crew that works <paramref name="hoursPerDay"/> of them in a day.</summary>
    public static InstallationEstimate Of(decimal hours, decimal hoursPerDay) =>
        // The most is what one appointment may last, compared before the cast: no figure overflows it.
        new(hours, (int)Math.Clamp(Math.Ceiling(hours * 2 / hoursPerDay), 1, PlannedTime.MaxDays * 2));
}

/// <summary>Estimating how long installations take, from what is on their quotes and the company's <see cref="InstallationTimes"/>.</summary>
internal static class InstallationEstimates
{
    /// <summary>
    /// The estimates of quotes by their ids. Those with nothing to install are left out, and so are all of them
    /// while the company has not said how long a unit takes: the extras alone would promise a short job.
    /// </summary>
    public static async Task<Dictionary<int, InstallationEstimate>> EstimateInstallationsAsync(
        this IAppDbContext context, IReadOnlyCollection<int> quoteIds, CancellationToken cancellationToken)
    {
        if (quoteIds.Count == 0
            || await context.InstallationTimes.AsNoTracking().FirstOrDefaultAsync(cancellationToken) is not { } times
            || times is { OutdoorUnitHours: 0, IndoorUnitHours: 0 })
        {
            return [];
        }

        var works = await context.Quotes
            .Where(q => quoteIds.Contains(q.Id))
            .Select(q => new
            {
                q.Id,
                q.Predisposed,
                OutdoorUnits = q.Products.Where(p => p.Role == ProductRole.ExternalUnit).Sum(p => p.Quantity),
                IndoorUnits = q.Products.Where(p => p.Role == ProductRole.InternalUnit).Sum(p => p.Quantity),
                AirOutlets = q.DuctedUnits.SelectMany(d => d.Outlets).Sum(o => o.VentCount),
                ExtraHours = q.Extras.Sum(e => e.Quantity * e.ExtraType.InstallationHours),
            })
            .ToListAsync(cancellationToken);

        return works
            .Select(w => (w.Id, Hours: w.OutdoorUnits * times.OutdoorUnitHours
                + w.IndoorUnits * (w.Predisposed ? times.PreparedIndoorUnitHours ?? times.IndoorUnitHours : times.IndoorUnitHours)
                + w.AirOutlets * times.AirOutletHours
                + w.ExtraHours))
            .Where(w => w.Hours > 0)
            .ToDictionary(w => w.Id, w => InstallationEstimate.Of(w.Hours, times.HoursPerDay));
    }
}
