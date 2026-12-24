using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="Interfaces.IInstallationService"/>: scheduling rules, optimistic concurrency and calendar fan-out.</summary>
public class InstallationService(
    IAppDbContext context,
    ICurrentUser currentUser,
    ICalendarNotifier notifier,
    IFileStorageService? storage = null) : IInstallationService
{
    // Built per instance: the store name is read through this request's context.
    private ListSort<ScheduledInstallation> listSort => new ListSort<ScheduledInstallation>(s => s.Id, "date", defaultDescending: true)
        .Add("date", s => s.Date)
        .Add("client", s => s.Quote.Client.FullName)
        .Add("store", s => context.Stores.Where(st => st.Id == s.StoreId).Select(st => st.Name).FirstOrDefault());

    private System.Linq.Expressions.Expression<Func<ScheduledInstallation, InstallationListItemDto>> ToListItem => s =>
        new InstallationListItemDto(
            s.Id, s.StoreId, context.Stores.Where(st => st.Id == s.StoreId).Select(st => st.Name).FirstOrDefault() ?? "", s.QuoteId,
            QuoteMappingExtensions.DisplayNumber(s.Quote.Number, s.Quote.Version, s.Quote.Revision),
            s.Quote.Client.FullName,
            s.Quote.InstallationCity ?? s.Quote.Client.City,
            s.Date, s.Slot!, s.ReportPdfPath != null,
            s.Installers.OrderBy(i => i.Installer.Name).Select(i => new InstallerSummaryDto(i.InstallerId, i.Installer.Name)).ToList(),
            s.HalfDays, s.Status, s.StatusReason);

    public async Task<PagedResult<InstallationListItemDto>> ListAsync(InstallationListQuery request, CancellationToken cancellationToken = default)
    {
        var query = context.ScheduledInstallations.AsQueryable();

        if (request.SearchTerm is { } search)
        {
            var term = search.ToLower();
            var number = int.TryParse(search, out var parsed) ? parsed : (int?)null;
            query = query.Where(s =>
                s.Quote.Number == number ||
                s.Quote.Client.FullName.ToLower().Contains(term) ||
                s.Quote.Client.Code.ToLower().Contains(term));
        }

        if (request.QuoteId is { } quoteId)
        {
            query = query.Where(s => s.QuoteId == quoteId);
        }

        // Installation dates are calendar days stored as midnight UTC (see the dates rule in ARCHITECTURE).
        if (request.From is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.TakingDaysFrom(start);
        }

        if (request.To is { } to)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(s => s.Date < end);
        }

        if (!string.IsNullOrEmpty(request.Status))
        {
            query = query.Where(s => s.Status == request.Status);
        }

        if (request.HasReportPdf is { } hasReport)
        {
            query = query.Where(s => (s.ReportPdfPath != null) == hasReport);
        }

        // Narrows within the stores the tenancy filter already allows; it can never reach another store.
        if (request.StoreId is { } storeId)
        {
            query = query.Where(s => s.StoreId == storeId);
        }

        if (!string.IsNullOrEmpty(request.Attention))
        {
            query = query.NeedingAttention(request.Attention, QuoteFollowUpService.Day(request.Today ?? DateTime.UtcNow),
                await context.GetAttentionLimitsAsync(cancellationToken));
        }

        return await query.ToPageAsync(request, listSort, ToListItem, cancellationToken);
    }

    public async Task<List<ScheduledInstallationDto>> GetCalendarAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        CalendarAppointments.EnsureWindow(from, to);
        var installations = await context.ScheduledInstallations
            .Include(s => s.Quote).ThenInclude(q => q.Client)
            .Include(s => s.Installers).ThenInclude(i => i.Installer)
            .TakingDays(from.Date, to.Date.AddDays(1))
            .OrderBy(s => s.Date).ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);
        return installations.Select(ToDto).ToList();
    }

    public async Task<ScheduledInstallationDto> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var installation = await LoadDetailedAsync(id, cancellationToken);
        return ToDto(installation);
    }

    public async Task<ScheduledInstallationDto> CreateAsync(UpsertScheduledInstallationRequest request, CancellationToken cancellationToken = default)
    {
        var quote = await context.Quotes.FirstOrDefaultAsync(q => q.Id == request.QuoteId, cancellationToken)
            ?? throw new NotFoundException(nameof(Quote), request.QuoteId);

        if (quote.CurrentStatus != QuoteStatusCodes.Confirmed)
        {
            throw new BusinessRuleException("Only confirmed quotes can be scheduled for installation.");
        }

        ValidateNotInThePast(request.Date);

        // An installation lives in its quote's store, whichever store the caller has selected.
        var installation = new ScheduledInstallation { QuoteId = request.QuoteId, StoreId = quote.StoreId };
        installation.Notes = request.Notes;
        installation.FloorPlanSketchJson = FloorPlanSketchValidator.Validate(request.FloorPlanSketch);
        await using (var plan = await context.BeginPlanningAsync(cancellationToken))
        {
            if (!request.Another && await context.ScheduledInstallations.AnyAsync(
                    s => s.QuoteId == request.QuoteId && s.Status != AppointmentStatusCodes.NotDone, cancellationToken))
            {
                throw new BusinessRuleException("This quote already has a scheduled installation — change that one, or plan another one for the same quote.");
            }

            await context.PlanCrewAsync(
                installation, PlannedTime.Of(request.Date, request.Slot, request.HalfDays), request.InstallerIds,
                request.AcceptConflicts, currentUser.Name, cancellationToken);
            context.ScheduledInstallations.Add(installation);
            await context.SaveChangesAsync(cancellationToken);
            await plan.CommitAsync(cancellationToken);
        }

        return await ReloadNotifyAsync(installation.Id, cancellationToken);
    }

    public async Task<ScheduledInstallationDto> UpdateAsync(int id, UpsertScheduledInstallationRequest request, CancellationToken cancellationToken = default)
    {
        var installation = await context.ScheduledInstallations
            .Include(s => s.Installers)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ScheduledInstallation), id);

        ValidateNotInThePast(request.Date);

        installation.Notes = request.Notes;
        installation.FloorPlanSketchJson = FloorPlanSketchValidator.Validate(request.FloorPlanSketch);
        await context.SaveCrewPlanAsync(
            installation, PlannedTime.Of(request.Date, request.Slot, request.HalfDays), request.InstallerIds,
            request.AcceptConflicts, currentUser.Name, cancellationToken);

        return await ReloadNotifyAsync(id, cancellationToken);
    }

    public async Task<ScheduledInstallationDto> RescheduleAsync(int id, RescheduleInstallationRequest request, CancellationToken cancellationToken = default)
    {
        var installation = await context.ScheduledInstallations
            .Include(s => s.Installers)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ScheduledInstallation), id);

        installation.EnsureUnchangedSince(request.RowVersion);
        ValidateNotInThePast(request.Date);

        await context.SaveCrewPlanAsync(
            installation, PlannedTime.Of(request.Date, request.Slot, installation.HalfDays), request.InstallerIds,
            request.AcceptConflicts, currentUser.Name, cancellationToken);

        return await ReloadNotifyAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var installation = await context.ScheduledInstallations.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ScheduledInstallation), id);
        context.ScheduledInstallations.Remove(installation);
        await context.SaveChangesAsync(cancellationToken);

        await notifier.AppointmentDeletedAsync(id, installation.StoreId, cancellationToken);

        if (storage is not null && installation.ReportPdfPath is not null)
        {
            await storage.TryDeleteAsync(installation.ReportPdfPath, cancellationToken);
        }
    }

    private static void ValidateNotInThePast(DateTime date)
    {
        if (date.Date < DateTime.UtcNow.Date)
        {
            throw new BusinessRuleException("Cannot schedule an installation in the past.");
        }
    }

    private async Task<ScheduledInstallationDto> ReloadNotifyAsync(int id, CancellationToken cancellationToken)
    {
        await notifier.AppointmentChangedAsync(await context.GetCalendarAppointmentAsync(id, cancellationToken), cancellationToken);
        return ToDto(await LoadDetailedAsync(id, cancellationToken));
    }

    private async Task<ScheduledInstallation> LoadDetailedAsync(int id, CancellationToken cancellationToken) =>
        await context.ScheduledInstallations
            .Include(s => s.Quote).ThenInclude(q => q.Client)
            .Include(s => s.Installers).ThenInclude(i => i.Installer)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ScheduledInstallation), id);

    private static ScheduledInstallationDto ToDto(ScheduledInstallation s) => new(
        s.Id,
        s.StoreId,
        s.QuoteId,
        s.Quote.DisplayNumber(),
        s.Quote.Client.FullName,
        s.Quote.InstallationCity ?? s.Quote.Client.City,
        s.Date,
        s.Slot!,
        s.Notes,
        s.ReportPdfPath is not null,
        s.ConcurrencyToken.ToString(),
        s.UpdatedAt,
        s.UpdatedBy,
        s.Installers.Select(i => new InstallerSummaryDto(i.InstallerId, i.Installer.Name)).ToList(),
        FloorPlanSketchJson.Parse(s.FloorPlanSketchJson),
        s.HalfDays,
        s.Status, s.StatusReason, s.StatusAt);
}
