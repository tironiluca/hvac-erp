using HvacErp.Application.Common;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Scheduling;

/// <summary>A quote to install or a repair to visit, in the one shape both are listed in.</summary>
internal sealed class UnscheduledJob
{
    public string Type { get; init; } = "";
    public int JobId { get; init; }
    public int StoreId { get; init; }

    /// <summary>The quote's number, or the repair's id: what a search for a number finds.</summary>
    public int Number { get; init; }
    public int? Version { get; init; }
    public int? Revision { get; init; }

    public string ClientName { get; init; } = "";
    public string ClientCode { get; init; } = "";
    public string? City { get; init; }
    public bool Urgent { get; init; }
    public DateTime Since { get; init; }
    public string? Description { get; init; }
}

/// <summary>The work nobody has planned yet, or that was planned and not done, quotes and repairs in one query.</summary>
internal static class UnscheduledJobs
{
    public static readonly ListSort<UnscheduledJob> Sort =
        // Two jobs may share an id, one of each type: told apart, so every order is a fixed one.
        new ListSort<UnscheduledJob>(j => j.JobId * 2 + (j.Type == AppointmentTypeCodes.Repair ? 1 : 0), "priority")
            .Add("priority", j => !j.Urgent, j => j.Since)
            .Add("since", j => j.Since)
            .Add("client", j => j.ClientName)
            // City by city however it was typed, each in the order of the list, to plan what is close together.
            .AddOptional(
                "city",
                j => j.City == null || j.City.Trim() == "" ? null : j.City.Trim().ToLower(),
                jobs => jobs.ThenBy(j => !j.Urgent).ThenBy(j => j.Since));

    /// <summary>Confirmed quotes without an installation and repairs with work to do without a visit.</summary>
    public static IQueryable<UnscheduledJob> Of(IAppDbContext context, string? type)
    {
        var quotes = context.Quotes
            .Where(q => q.CurrentStatus == QuoteStatusCodes.Confirmed && !q.ScheduledInstallations.Any(i => i.Status != AppointmentStatusCodes.NotDone))
            .Select(q => new UnscheduledJob
            {
                Type = AppointmentTypeCodes.Installation, JobId = q.Id, StoreId = q.StoreId,
                Number = q.Number, Version = q.Version, Revision = q.Revision,
                ClientName = q.Client.FullName, ClientCode = q.Client.Code, City = q.InstallationCity ?? q.Client.City,
                Urgent = false,
                Since = q.StatusEvents.Where(e => e.Status == QuoteStatusCodes.Confirmed).Max(e => (DateTime?)e.OccurredAt) ?? q.CreatedAt,
                Description = null,
            });

        var over = context.RepairStatuses.Where(s => s.IsTerminal).Select(s => s.Code);
        var repairs = context.Repairs
            // Awaiting payment: the work is done.
            .Where(r => !over.Contains(r.Status) && r.Status != RepairStatusCodes.AwaitingPayment
                && !r.ScheduleEntries.Any(v => v.Status != AppointmentStatusCodes.NotDone))
            .Select(r => new UnscheduledJob
            {
                Type = AppointmentTypeCodes.Repair, JobId = r.Id, StoreId = r.StoreId,
                Number = r.Id, Version = null, Revision = null,
                ClientName = r.Client.FullName, ClientCode = r.Client.Code, City = r.Quote!.InstallationCity ?? r.Client.City,
                Urgent = r.Urgent,
                Since = r.InsertedAt,
                Description = r.Description,
            });

        return type switch
        {
            null or "" => quotes.Concat(repairs),
            AppointmentTypeCodes.Installation => quotes,
            AppointmentTypeCodes.Repair => repairs,
            _ => throw Unknown(type),
        };
    }

    /// <summary>The refusal of an appointment type that jobs are not planned with.</summary>
    public static BusinessRuleException Unknown(string type) =>
        new($"'{type}' is not a type of appointment. Types: {AppointmentTypeCodes.Installation}, {AppointmentTypeCodes.Repair}.");
}
