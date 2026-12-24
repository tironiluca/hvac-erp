using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Modules;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IDashboardService"/>: a handful of small aggregate queries, no tracking.</summary>
public class DashboardService(IAppDbContext context, TimeProvider clock, IModuleSwitches? modules = null, ICurrentUser? currentUser = null) : IDashboardService
{
    private const int OldestOpenCount = 5;
    private const int ActivityCount = 10;
    private const int FollowUpCount = 8;
    private const int TodayCount = 12;

    /// <inheritdoc />
    public async Task<DashboardDto> GetAsync(DateTime? weekStart, DateTime? today = null, CancellationToken cancellationToken = default)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var from = (weekStart ?? MondayOf(now)).Date;
        var to = from.AddDays(7);

        return new DashboardDto(
            DateTime.SpecifyKind(from, DateTimeKind.Utc),
            await GetQuotePipelineAsync(now, cancellationToken),
            await GetOpenRepairsByStatusAsync(cancellationToken),
            await CountUrgentOpenRepairsAsync(cancellationToken),
            await GetWeekInstallationsAsync(from, to, cancellationToken),
            await GetRecentActivityAsync(cancellationToken),
            // Orders that did not reach the ERP and need someone to look (zero while it is off, and
            // while the module is switched off: nobody could act on them).
            (modules ?? AllModulesOn.Instance).IsEnabled(AppModules.Erp)
                ? await context.ErpOrderExports.CountAsync(e => e.Status == ErpExportStatuses.Failed, cancellationToken)
                : 0,
            await GetFollowUpsAsync(QuoteFollowUpService.Day(today ?? now), cancellationToken),
            await GetTodayAsync(QuoteFollowUpService.Day(today ?? now), cancellationToken));
    }

    /// <inheritdoc />
    public async Task<List<AttentionDto>> GetAttentionAsync(DateTime? today = null, CancellationToken cancellationToken = default)
    {
        currentUser?.EnsureInRole("review what needs attention", UserRole.Sales, UserRole.Admin);
        var now = clock.GetUtcNow().UtcDateTime;
        var day = QuoteFollowUpService.Day(today ?? now);
        var limits = await context.GetAttentionLimitsAsync(cancellationToken);
        List<AttentionDto> found =
        [
            new(Attention.IdleQuotes, await context.Quotes.NeedingAttention(Attention.IdleQuotes, day, limits, context).CountAsync(cancellationToken), limits.IdleQuoteDays),
            new(Attention.OverdueFollowUps, await context.Quotes.NeedingAttention(Attention.OverdueFollowUps, day, limits, context).CountAsync(cancellationToken)),
            new(Attention.LateInstallations, await context.ScheduledInstallations.NeedingAttention(Attention.LateInstallations, day, limits).CountAsync(cancellationToken)),
            new(Attention.LateVisits, await context.Repairs.NeedingAttention(Attention.LateVisits, day, limits, context).CountAsync(cancellationToken)),
        ];
        if (currentUser?.Role == UserRole.Admin && (modules ?? AllModulesOn.Instance).IsEnabled(AppModules.Erp))
        {
            found.Add(new(Attention.FailedExports, await context.ErpOrderExports.CountAsync(e => e.Status == ErpExportStatuses.Failed, cancellationToken)));
            found.Add(new(Attention.StalledExports, await context.ErpOrderExports.Stalled(now, limits).CountAsync(cancellationToken), limits.StalledExportHours));
        }

        return found;
    }

    private async Task<DashboardTodayDto> GetTodayAsync(DateTime today, CancellationToken cancellationToken)
    {
        var slotOrder = await context.DaySlots.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.SortOrder, cancellationToken);
        var all = await context.Appointments.TakingDays(today, today.AddDays(1)).ToCalendarAsync(cancellationToken);
        var jobs = all.FindAll(a => a.Type != AppointmentTypeCodes.Block);
        return new DashboardTodayDto(
            jobs.Count,
            jobs.Count(a => a.Status == AppointmentStatusCodes.Done),
            jobs.Count(a => a.Status == AppointmentStatusCodes.NotDone),
            all.OrderBy(a => a.Status is AppointmentStatusCodes.Done or AppointmentStatusCodes.NotDone)
                // By the time of day it takes today: a longer job may have begun in another one.
                .ThenBy(a => new PlannedTime(a.Date, a.Slot, a.HalfDays).Days().First(d => d.Day == today).Slot is { } slot
                    ? slotOrder.GetValueOrDefault(slot) : int.MaxValue)
                .ThenBy(a => a.Id)
                .Take(TodayCount)
                .ToList());
    }

    private async Task<DashboardFollowUpsDto> GetFollowUpsAsync(DateTime today, CancellationToken cancellationToken)
    {
        if (currentUser?.ProfileId() is not { } me)
        {
            return new DashboardFollowUpsDto(0, 0, []);
        }

        // Through the quotes, so the caller's stores apply (a follow-up is filtered by company only).
        var due = context.Quotes.AsNoTracking()
            .SelectMany(q => q.FollowUps.Where(f => f.OwnerId == me && f.DoneAt == null && f.DueDate <= today));

        var first = await due
            .OrderBy(f => f.DueDate).ThenBy(f => f.Id)
            .Take(FollowUpCount)
            .Select(f => new
            {
                f.Id, f.QuoteId, f.Quote.Number, f.Quote.Version, f.Quote.Revision,
                f.Quote.Client.FullName, f.Quote.Client.Mobile, f.Quote.Client.Phone, f.DueDate, f.Note,
            })
            .ToListAsync(cancellationToken);
        // Counted only when the list may not hold them all.
        var total = first.Count < FollowUpCount ? first.Count : await due.CountAsync(cancellationToken);
        var overdue = first.Count < FollowUpCount
            ? first.Count(f => f.DueDate < today)
            : await due.CountAsync(f => f.DueDate < today, cancellationToken);

        return new DashboardFollowUpsDto(overdue, total - overdue, first
            .Select(f => new DashboardFollowUpDto(
                f.Id, f.QuoteId, QuoteMappingExtensions.DisplayNumber(f.Number, f.Version, f.Revision), f.FullName,
                string.IsNullOrWhiteSpace(f.Mobile) ? f.Phone : f.Mobile, f.DueDate, f.Note))
            .ToList());
    }

    private static DateTime MondayOf(DateTime date) =>
        date.Date.AddDays(-(((int)date.DayOfWeek + 6) % 7));

    private async Task<QuotePipelineDto> GetQuotePipelineAsync(DateTime now, CancellationToken cancellationToken)
    {
        var byStatus = await context.Quotes.AsNoTracking()
            .GroupBy(q => q.CurrentStatus)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);

        var since = now.AddDays(-30);
        // Events belong to the tenant, not a store. Reach them through the scoped quotes;
        // counting events directly includes confirmations in stores outside the current selection.
        var confirmedRecently = await context.Quotes.AsNoTracking()
            .CountAsync(q => q.StatusEvents.Any(e =>
                e.Status == QuoteStatusCodes.Confirmed && e.OccurredAt >= since && e.OccurredAt <= now),
                cancellationToken);

        var oldestOpen = await context.Quotes.AsNoTracking()
            .Include(q => q.Client)
            .Where(q => q.CurrentStatus != QuoteStatusCodes.Confirmed)
            .OrderBy(q => q.CreatedAt)
            .Take(OldestOpenCount)
            .ToListAsync(cancellationToken);

        return new QuotePipelineDto(
            byStatus.GetValueOrDefault(QuoteStatusCodes.Draft),
            byStatus.GetValueOrDefault(QuoteStatusCodes.SurveyDone),
            byStatus.GetValueOrDefault(QuoteStatusCodes.Recalled),
            confirmedRecently,
            oldestOpen.Select(q => q.ToListItemDto()).ToList());
    }

    private async Task<List<StatusCountDto>> GetOpenRepairsByStatusAsync(CancellationToken cancellationToken)
    {
        var openStatuses = await context.RepairStatuses.AsNoTracking()
            .Where(s => s.Active && !s.IsTerminal)
            .OrderBy(s => s.SortOrder)
            .Select(s => s.Code)
            .ToListAsync(cancellationToken);

        var counts = await context.Repairs.AsNoTracking()
            .Where(r => openStatuses.Contains(r.Status))
            .GroupBy(r => r.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Status, x => x.Count, cancellationToken);

        return openStatuses.Select(s => new StatusCountDto(s, counts.GetValueOrDefault(s))).ToList();
    }

    private async Task<int> CountUrgentOpenRepairsAsync(CancellationToken cancellationToken)
    {
        var terminal = context.RepairStatuses.Where(s => s.IsTerminal).Select(s => s.Code);
        return await context.Repairs.AsNoTracking()
            .CountAsync(r => r.Urgent && !terminal.Contains(r.Status), cancellationToken);
    }

    private async Task<List<DashboardInstallationDto>> GetWeekInstallationsAsync(DateTime from, DateTime to, CancellationToken cancellationToken)
    {
        var slotOrder = await context.DaySlots.AsNoTracking()
            .ToDictionaryAsync(s => s.Code, s => s.SortOrder, cancellationToken);

        var installations = await context.ScheduledInstallations.AsNoTracking()
            .TakingDays(from, to)
            .Include(s => s.Quote).ThenInclude(q => q.Client)
            .Include(s => s.Installers).ThenInclude(i => i.Installer)
            .ToListAsync(cancellationToken);

        return installations
            .OrderBy(s => s.Date)
            .ThenBy(s => slotOrder.GetValueOrDefault(s.Slot!))
            .Select(s => new DashboardInstallationDto(
                s.Id,
                s.QuoteId,
                s.Quote.DisplayNumber(),
                s.Quote.Client.FullName,
                s.Quote.InstallationCity ?? s.Quote.Client.City,
                s.Date,
                s.Slot!,
                s.Installers.Select(i => i.Installer.Name).OrderBy(n => n).ToList(),
                s.HalfDays,
                s.Status))
            .ToList();
    }

    private async Task<List<ActivityItemDto>> GetRecentActivityAsync(CancellationToken cancellationToken)
    {
        var quoteEvents = await context.QuoteStatusEvents.AsNoTracking()
            .OrderByDescending(e => e.OccurredAt)
            .Take(ActivityCount)
            .Select(e => new
            {
                e.QuoteId, e.Quote.Number, e.Quote.Version, e.Quote.Revision,
                Client = e.Quote.Client.FullName, e.Status, e.OccurredAt, e.ChangedBy,
            })
            .ToListAsync(cancellationToken);

        var repairEvents = await context.RepairStatusEvents.AsNoTracking()
            .OrderByDescending(e => e.OccurredAt)
            .Take(ActivityCount)
            .Select(e => new { e.RepairId, Client = e.Repair.Client.FullName, e.Status, e.OccurredAt, e.ChangedBy })
            .ToListAsync(cancellationToken);

        return quoteEvents
            .Select(e => new ActivityItemDto("Quote", e.QuoteId,
                e.Revision > 0 ? $"{e.Number}/{e.Version}.{e.Revision}" : $"{e.Number}/{e.Version}",
                e.Client, e.Status, e.OccurredAt, e.ChangedBy))
            .Concat(repairEvents.Select(e => new ActivityItemDto("Repair", e.RepairId, $"#{e.RepairId}",
                e.Client, e.Status, e.OccurredAt, e.ChangedBy)))
            .OrderByDescending(a => a.OccurredAt)
            .Take(ActivityCount)
            .ToList();
    }
}
