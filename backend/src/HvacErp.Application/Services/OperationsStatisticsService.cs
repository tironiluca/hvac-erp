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
            await GetJobsAsync(period, storeId, cancellationToken));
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
}
