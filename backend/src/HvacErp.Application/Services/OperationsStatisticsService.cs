using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace HvacErp.Application.Services;

/// <inheritdoc cref="IOperationsStatisticsService"/>
public class OperationsStatisticsService(IAppDbContext context, TimeProvider clock) : IOperationsStatisticsService
{
    public async Task<OperationsDto> GetAsync(DateOnly? from, DateOnly? to, int? storeId = null, CancellationToken cancellationToken = default)
    {
        var period = ReportPeriod.Of(from, to, clock);
        return new OperationsDto(period.First, period.Last,
            await GetLeadTimeAsync(period, storeId, cancellationToken),
            await GetRepairsAsync(period, storeId, cancellationToken),
            await GetJobsAsync(period, storeId, cancellationToken),
            await GetCrewsAsync(period, storeId, cancellationToken));
    }

    private async Task<LeadTimeDto> GetLeadTimeAsync(ReportPeriod period, int? storeId, CancellationToken cancellationToken)
    {
        var (start, end) = (period.Start, period.End);
        // The first one that went ahead, or still can: a day the work was not done is not the day it was installed.
        var waits = await context.ScheduledInstallations.AsNoTracking()
            .Where(i => (storeId == null || i.StoreId == storeId) && i.Status != AppointmentStatusCodes.NotDone
                && i.Date >= start && i.Date < end
                && !context.ScheduledInstallations.Any(o => o.QuoteId == i.QuoteId && o.Status != AppointmentStatusCodes.NotDone
                    && (o.Date < i.Date || (o.Date == i.Date && o.Id < i.Id)))
                && i.Quote.StatusEvents.Any(e => e.Status == QuoteStatusCodes.Confirmed))
            .Select(i => new { i.Date, Yes = i.Quote.StatusEvents.Where(e => e.Status == QuoteStatusCodes.Confirmed).Min(e => e.OccurredAt) })
            .ToListAsync(cancellationToken);
        // Calendar days: an installation has no hour.
        var days = waits.Select(w => Math.Max(0, (w.Date.Date - w.Yes.Date).TotalDays)).ToList();
        return new LeadTimeDto(days.Count, ReportPeriod.Median(days), days.Count(d => d <= 30));
    }

    private async Task<List<RepairTurnaroundDto>> GetRepairsAsync(ReportPeriod period, int? storeId, CancellationToken cancellationToken)
    {
        var (start, end) = (period.Start, period.End);
        var repairs = context.Repairs.AsNoTracking().Where(r => storeId == null || r.StoreId == storeId);
        var opened = await repairs.Where(r => r.InsertedAt >= start && r.InsertedAt < end)
            .GroupBy(r => r.Type)
            .Select(g => new { Type = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        // Over when it was first closed for good: one reopened took until it was closed again, and one the installers
        // closed did not take longer because the office closed it later.
        var over = await context.RepairStatuses.Where(s => s.IsTerminal).Select(s => s.Code).ToListAsync(cancellationToken);
        var closed = await repairs
            .Where(r => over.Contains(r.Status) && r.StatusEvents.Any(e => e.OccurredAt >= start))
            .Select(r => new
            {
                r.Type, r.InsertedAt,
                ClosedAt = r.StatusEvents
                    .Where(e => over.Contains(e.Status) && !r.StatusEvents.Any(l => l.OccurredAt > e.OccurredAt && !over.Contains(l.Status)))
                    .Min(e => (DateTime?)e.OccurredAt),
            })
            .Where(r => r.ClosedAt >= start && r.ClosedAt < end)
            .ToListAsync(cancellationToken);

        return Enum.GetValues<RepairType>().Select(type =>
        {
            var days = closed.Where(r => r.Type == type).Select(r => Math.Max(0, (r.ClosedAt!.Value - r.InsertedAt).TotalDays)).ToList();
            return new RepairTurnaroundDto(type, opened.FirstOrDefault(o => o.Type == type)?.Count ?? 0, days.Count,
                ReportPeriod.Median(days), days.Count(d => d <= 7));
        }).ToList();
    }

    private async Task<JobResultsDto> GetJobsAsync(ReportPeriod period, int? storeId, CancellationToken cancellationToken)
    {
        var results = await context.Appointments.AsNoTracking()
            .Where(a => (storeId == null || a.StoreId == storeId) && !(a is TimeBlock))
            .TakingDaysFrom(period.Start).OverBefore(period.End)
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        int Of(string status) => results.FirstOrDefault(r => r.Status == status)?.Count ?? 0;
        var (done, notDone) = (Of(AppointmentStatusCodes.Done), Of(AppointmentStatusCodes.NotDone));
        return new JobResultsDto(done, notDone, results.Sum(r => r.Count) - done - notDone);
    }

    private async Task<List<CrewUseDto>> GetCrewsAsync(ReportPeriod period, int? storeId, CancellationToken cancellationToken)
    {
        var tenant = context.Tenant;
        if (storeId is { } asked && !tenant.CanAccessStore(asked)) return [];

        var installers = (await context.Installers.AsNoTracking().Where(i => i.Active)
                .Select(i => new { i.Id, i.Crew, i.StoreId, StoreName = i.Store == null ? null : i.Store.Name })
                .ToListAsync(cancellationToken))
            .FindAll(i => i.StoreId is not { } own || (storeId is null ? tenant.CanAccessStore(own) : own == storeId));
        if (installers.Count == 0) return [];

        var ids = installers.ConvertAll(i => i.Id);
        var tenantId = tenant.RequireTenantId();
        // Without the filters: who works for several stores is just as busy in one the caller does not see. The company
        // is asked for by hand instead, and only half-days are counted.
        var bookings = await context.Appointments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Status != AppointmentStatusCodes.NotDone)
            .TakingDays(period.Start, period.End)
            .SelectMany(a => a.Installers.Where(i => ids.Contains(i.InstallerId)),
                (a, i) => new { i.InstallerId, a.Date, a.Slot, a.HalfDays, Reserved = a is TimeBlock })
            .ToListAsync(cancellationToken);
        var daysOff = await context.GetDaysOffAsync(period.Start, period.End.AddDays(-1), ids, cancellationToken);

        var workingDays = Enumerable.Range(period.First.DayNumber, period.Last.DayNumber - period.First.DayNumber + 1)
            .Where(day => DateOnly.FromDayNumber(day).DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));
        var working = workingDays.SelectMany(day => new[] { day * 2, day * 2 + 1 }).ToHashSet();
        var closed = daysOff.Where(d => d.InstallerId is null).SelectMany(d => HalvesOf(DaysOff.TimeOf(d.FirstDay, d.LastDay, d.Slot))).ToHashSet();
        var bookingsOf = bookings.ToLookup(b => b.InstallerId);
        var leaveOf = daysOff.Where(d => d.InstallerId is not null).ToLookup(d => d.InstallerId!.Value);

        (int Available, int Booked, int Extra) UseOf(int installerId)
        {
            var available = working.Except(closed)
                .Except(leaveOf[installerId].SelectMany(d => HalvesOf(DaysOff.TimeOf(d.FirstDay, d.LastDay, d.Slot))))
                .Except(bookingsOf[installerId].Where(b => b.Reserved).SelectMany(b => HalvesOf(new PlannedTime(b.Date, b.Slot, b.HalfDays))))
                .ToHashSet();
            // Two visits in one half-day take it once.
            var jobs = bookingsOf[installerId].Where(b => !b.Reserved).ToList();
            var work = jobs.SelectMany(b => HalvesOf(new PlannedTime(b.Date, b.Slot, b.HalfDays))).ToHashSet();
            foreach (var visit in jobs.Where(b => b.Slot is null))
            {
                // Some time that day: a half that is still free, if there is one.
                var morning = DateOnly.FromDateTime(visit.Date).DayNumber * 2;
                int[] free = [.. new[] { morning, morning + 1 }.Where(half => !work.Contains(half)).OrderByDescending(available.Contains)];
                if (free.Length > 0) work.Add(free[0]);
            }

            work.RemoveWhere(half => half / 2 < period.First.DayNumber || half / 2 > period.Last.DayNumber);
            var booked = work.Count(available.Contains);
            return (available.Count, booked, work.Count - booked);
        }

        return installers.GroupBy(i => new { i.Crew, i.StoreId, i.StoreName })
            .OrderBy(g => g.Key.Crew is null).ThenBy(g => g.Key.Crew).ThenBy(g => g.Key.StoreName)
            .Select(g =>
            {
                var use = g.Select(i => UseOf(i.Id)).ToList();
                return new CrewUseDto(g.Key.Crew, g.Key.StoreId, g.Key.StoreName, use.Count, use.Sum(u => u.Available), use.Sum(u => u.Booked), use.Sum(u => u.Extra));
            })
            .ToList();
    }

    /// <summary>The half-days it takes, numbered from the first day there is; none when only the day is known.</summary>
    private static IEnumerable<int> HalvesOf(PlannedTime time) => time.Days().SelectMany(d =>
    {
        var morning = DateOnly.FromDateTime(d.Day).DayNumber * 2;
        return d.Slot switch
        {
            DaySlotCodes.Morning => new[] { morning },
            DaySlotCodes.Afternoon => [morning + 1],
            DaySlotCodes.FullDay => [morning, morning + 1],
            _ => [],
        };
    });
}
