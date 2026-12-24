using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Common;

/// <summary>
/// What needs someone to step in: the rule of each kind, used by its count on the dashboard
/// (<c>GET /api/dashboard/attention</c>) and by the list the count opens, so the two agree.
/// </summary>
public static class Attention
{
    /// <summary>
    /// Open quotes with nothing new for <see cref="IdleQuoteDays"/> days (no status, edit or follow-up done) and nobody
    /// due to call. Not counted: a quote older than <see cref="QuoteDays"/> days, one a later revision
    /// replaces, and one whose number has a confirmed quote.
    /// </summary>
    public const string IdleQuotes = nameof(IdleQuotes);

    /// <summary>Quotes with a follow-up still to do whose day has passed, whoever it is for.</summary>
    public const string OverdueFollowUps = nameof(OverdueFollowUps);

    /// <summary>Installations whose last day has passed, by at most <see cref="AppointmentDays"/> days, that are neither done nor not done.</summary>
    public const string LateInstallations = nameof(LateInstallations);

    /// <summary>Open repairs with a visit whose day has passed, by at most <see cref="AppointmentDays"/> days, that is neither done nor not done.</summary>
    public const string LateVisits = nameof(LateVisits);

    /// <summary>Orders the ERP did not accept.</summary>
    public const string FailedExports = nameof(FailedExports);

    /// <summary>Orders waiting to be sent to the ERP for more than <see cref="StalledExportHours"/> hours: a retry gives up long before.</summary>
    public const string StalledExports = nameof(StalledExports);

    /// <summary>Days without news after which an open quote is idle.</summary>
    public const int IdleQuoteDays = 30;

    /// <summary>The age in days past which an open quote is history, not work.</summary>
    public const int QuoteDays = 180;

    /// <summary>How many days back an appointment nobody closed still counts.</summary>
    public const int AppointmentDays = 60;

    /// <summary>Hours after which an order still waiting for the ERP is stalled.</summary>
    public const int StalledExportHours = 24;

    /// <summary>The quotes of one kind, on the caller's calendar day <paramref name="today"/>.</summary>
    public static IQueryable<Quote> NeedingAttention(this IQueryable<Quote> quotes, string kind, DateTime today, IAppDbContext context)
    {
        var quiet = today.AddDays(-IdleQuoteDays);
        var oldest = today.AddDays(-QuoteDays);
        return kind switch
        {
            IdleQuotes => quotes.Where(q =>
                q.CreatedAt >= oldest && q.CreatedAt < quiet
                && (q.UpdatedAt == null || q.UpdatedAt < quiet)
                && !q.StatusEvents.Any(e => e.OccurredAt >= quiet)
                && !q.FollowUps.Any(f => f.DoneAt == null || f.DoneAt >= quiet)).Open(context),
            OverdueFollowUps => quotes.Where(q => q.FollowUps.Any(f => f.DoneAt == null && f.DueDate < today)),
            _ => throw Unknown(kind),
        };
    }

    /// <inheritdoc cref="NeedingAttention(IQueryable{Quote}, string, DateTime, IAppDbContext)"/>
    public static IQueryable<ScheduledInstallation> NeedingAttention(this IQueryable<ScheduledInstallation> installations, string kind, DateTime today) =>
        kind == LateInstallations ? installations.Late(today) : throw Unknown(kind);

    /// <inheritdoc cref="NeedingAttention(IQueryable{Quote}, string, DateTime, IAppDbContext)"/>
    public static IQueryable<Repair> NeedingAttention(this IQueryable<Repair> repairs, string kind, DateTime today, IAppDbContext context)
    {
        if (kind != LateVisits) throw Unknown(kind);
        var over = context.RepairStatuses.Where(s => s.IsTerminal).Select(s => s.Code);
        var late = context.RepairScheduleEntries.Late(today).Select(v => v.RepairId);
        return repairs.Where(r => !over.Contains(r.Status) && late.Contains(r.Id));
    }

    /// <summary>
    /// The quotes a client can still say yes to: not confirmed, not replaced by a later revision, and with no
    /// confirmed quote of the same number.
    /// </summary>
    public static IQueryable<Quote> Open(this IQueryable<Quote> quotes, IAppDbContext context) =>
        quotes.Where(q => q.CurrentStatus != QuoteStatusCodes.Confirmed
            && !context.Quotes.Any(o => o.StoreId == q.StoreId && o.Number == q.Number
                && (o.CurrentStatus == QuoteStatusCodes.Confirmed || (o.Version == q.Version && o.Revision > q.Revision))));

    /// <summary>The orders waiting for the ERP for too long at <paramref name="now"/>.</summary>
    public static IQueryable<ErpOrderExport> Stalled(this IQueryable<ErpOrderExport> exports, DateTime now)
    {
        var since = now.AddHours(-StalledExportHours);
        return exports.Where(e => e.Status == ErpExportStatuses.Pending && e.CreatedAt < since);
    }

    private static IQueryable<T> Late<T>(this IQueryable<T> appointments, DateTime today) where T : Appointment
    {
        var oldest = today.AddDays(-AppointmentDays);
        return appointments.OverBefore(today).Where(a =>
            a.Date >= oldest && a.Status != AppointmentStatusCodes.Done && a.Status != AppointmentStatusCodes.NotDone);
    }

    private static BusinessRuleException Unknown(string kind) => new($"This list has no '{kind}' to show.");
}
