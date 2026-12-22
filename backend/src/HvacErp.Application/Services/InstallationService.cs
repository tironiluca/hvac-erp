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
    IInstallationCalendarNotifier notifier,
    IFileStorageService? storage = null) : IInstallationService
{
    /// <summary>The longest calendar window one request may load (a month grid is at most six weeks).</summary>
    public const int MaxCalendarDays = 93;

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
            s.Date, s.Slot, s.ReportPdfPath != null,
            s.Installers.OrderBy(i => i.Installer.Name).Select(i => new InstallerSummaryDto(i.InstallerId, i.Installer.Name)).ToList());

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

        // Installation dates are calendar days stored as midnight UTC (see the dates rule in ARCHITECTURE).
        if (request.From is { } from)
        {
            var start = from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(s => s.Date >= start);
        }

        if (request.To is { } to)
        {
            var end = to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            query = query.Where(s => s.Date < end);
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

        return await query.ToPageAsync(request, listSort, ToListItem, cancellationToken);
    }

    public async Task<List<ScheduledInstallationDto>> GetCalendarAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        if (to < from)
        {
            throw new BusinessRuleException("The calendar window ends before it starts.");
        }

        if ((to - from).TotalDays > MaxCalendarDays)
        {
            throw new BusinessRuleException($"The calendar window is at most {MaxCalendarDays} days.");
        }

        var installations = await context.ScheduledInstallations
            .Include(s => s.Quote).ThenInclude(q => q.Client)
            .Include(s => s.Installers).ThenInclude(i => i.Installer)
            .Where(s => s.Date >= from && s.Date <= to)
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

        var alreadyScheduled = await context.ScheduledInstallations.AnyAsync(s => s.QuoteId == request.QuoteId, cancellationToken);
        if (alreadyScheduled)
        {
            throw new BusinessRuleException("This quote already has a scheduled installation — update it instead of creating a new one.");
        }

        // An installation lives in its quote's store, whichever store the caller has selected.
        var installation = new ScheduledInstallation { QuoteId = request.QuoteId, StoreId = quote.StoreId };
        installation.Notes = request.Notes;
        installation.FloorPlanSketchJson = FloorPlanSketchValidator.Validate(request.FloorPlanSketch);
        await using (var plan = await BeginPlanningAsync(cancellationToken))
        {
            await ApplyScheduleAsync(installation, request.Date, request.Slot, request.InstallerIds, request.AcceptConflicts, cancellationToken);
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
        await SaveScheduleAsync(installation, request.Date, request.Slot, request.InstallerIds, request.AcceptConflicts, cancellationToken);

        return await ReloadNotifyAsync(id, cancellationToken);
    }

    public async Task<ScheduledInstallationDto> RescheduleAsync(int id, RescheduleInstallationRequest request, CancellationToken cancellationToken = default)
    {
        var installation = await context.ScheduledInstallations
            .Include(s => s.Installers)
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ScheduledInstallation), id);

        // The caller moved a card it last saw as `RowVersion`; if the stored token has moved on,
        // someone else got there first — bail out so the UI can revert and refresh.
        if (!string.IsNullOrEmpty(request.RowVersion)
            && Guid.TryParse(request.RowVersion, out var seen)
            && seen != installation.ConcurrencyToken)
        {
            throw new ConflictException("This installation was changed by someone else — your calendar has been refreshed.");
        }

        ValidateNotInThePast(request.Date);

        await SaveScheduleAsync(installation, request.Date, request.Slot, request.InstallerIds, request.AcceptConflicts, cancellationToken);

        return await ReloadNotifyAsync(id, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var installation = await context.ScheduledInstallations.FirstOrDefaultAsync(s => s.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(ScheduledInstallation), id);
        context.ScheduledInstallations.Remove(installation);
        await context.SaveChangesAsync(cancellationToken);

        await notifier.InstallationDeletedAsync(id, installation.StoreId, cancellationToken);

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

    /// <summary>From here to the commit nobody else books anyone in this company, so who was free stays free.</summary>
    private Task<IExclusiveTransaction> BeginPlanningAsync(CancellationToken cancellationToken) =>
        context.BeginExclusiveAsync(ExclusiveScope.FieldSchedule, context.Tenant.RequireTenantId(), cancellationToken);

    /// <summary>
    /// Replaces the date, slot and installers of a scheduled installation and saves it. Installers it already
    /// had may stay although retired, or moved to another store, since; newly added ones must be offered here.
    /// </summary>
    private async Task SaveScheduleAsync(
        ScheduledInstallation installation, DateTime date, string slot, List<int> installerIds, bool acceptConflicts, CancellationToken cancellationToken)
    {
        await using var plan = await BeginPlanningAsync(cancellationToken);
        var previous = installation.Installers.Select(i => i.InstallerId).ToList();
        context.InstallationInstallers.RemoveRange(installation.Installers);
        installation.Installers.Clear();
        await ApplyScheduleAsync(installation, date, slot, installerIds, acceptConflicts, cancellationToken, previous);
        await SaveGuardingConcurrencyAsync(cancellationToken);
        await plan.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Puts date, slot and installers on the installation. Someone already booked at that time is refused
    /// unless <paramref name="acceptConflicts"/>; an edit that leaves day and slot alone asks only about whom it adds.
    /// </summary>
    private async Task ApplyScheduleAsync(
        ScheduledInstallation installation, DateTime date, string slot, List<int> installerIds, bool acceptConflicts,
        CancellationToken cancellationToken, IReadOnlyCollection<int>? previous = null)
    {
        var moved = previous is null || installation.Date.Date != date.Date || installation.Slot != slot;
        // A retired slot the installation already has may stay on it.
        await context.DaySlots.EnsureOfferedCodeAsync(slot, installation.Slot, "day slot", cancellationToken);
        installation.Date = date;
        installation.Slot = slot;

        await context.EnsureOfferedInstallersAsync(installerIds, previous ?? [], installation.StoreId, cancellationToken);
        if (!acceptConflicts)
        {
            await context.EnsureFreeAsync(
                moved ? installerIds : installerIds.Except(previous!).ToList(), date, slot, installation.Id, cancellationToken);
        }

        foreach (var installerId in installerIds.Distinct())
        {
            installation.Installers.Add(new InstallationInstaller { InstallerId = installerId });
        }

        installation.ConcurrencyToken = Guid.NewGuid();
        installation.UpdatedAt = DateTime.UtcNow;
        installation.UpdatedBy = currentUser.Name;
    }

    private async Task SaveGuardingConcurrencyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new ConflictException("This installation was changed by someone else — your calendar has been refreshed.");
        }
    }

    private async Task<ScheduledInstallationDto> ReloadNotifyAsync(int id, CancellationToken cancellationToken)
    {
        var dto = ToDto(await LoadDetailedAsync(id, cancellationToken));
        await notifier.InstallationChangedAsync(dto, cancellationToken);
        return dto;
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
        s.Slot,
        s.Notes,
        s.ReportPdfPath is not null,
        s.ConcurrencyToken.ToString(),
        s.UpdatedAt,
        s.UpdatedBy,
        s.Installers.Select(i => new InstallerSummaryDto(i.InstallerId, i.Installer.Name)).ToList(),
        FloorPlanSketchJson.Parse(s.FloorPlanSketchJson));
}
