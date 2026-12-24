using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="Interfaces.IRepairService"/> over EF Core.</summary>
public class RepairService(
    IAppDbContext context, ICurrentUser currentUser, IFileStorageService? storage = null, ICalendarNotifier? notifier = null) : IRepairService
{
    // Built per instance: the status order reads the lookup table through this request's context.
    private readonly ListSort<Repair> listSort = new ListSort<Repair>(r => r.Id, "insertedAt", defaultDescending: true)
        .Add("insertedAt", r => r.InsertedAt)
        .Add("type", r => r.Type)
        .Add("client", r => r.Client.FullName)
        .AddOptional("brand", r => r.Brand)
        .Add("status", r => context.RepairStatuses.Where(s => s.Code == r.Status).Select(s => s.SortOrder).FirstOrDefault())
        .Add("total", r => r.ServiceItems.Sum(s => s.Quantity * s.UnitPrice) + r.Rounding)
        .Add("store", r => context.Stores.Where(st => st.Id == r.StoreId).Select(st => st.Name).FirstOrDefault());

    // Per instance too: the store name is read through this request's context.
    private System.Linq.Expressions.Expression<Func<Repair, RepairListItemDto>> ToListItem => r => new RepairListItemDto(
        r.Id, r.Type, r.Status, r.ClientId, r.Client.FullName, r.Brand, r.Description, r.Urgent, r.InsertedAt,
        r.ServiceItems.Sum(s => s.Quantity * s.UnitPrice) + r.Rounding,
        r.StoreId, context.Stores.Where(st => st.Id == r.StoreId).Select(st => st.Name).FirstOrDefault() ?? "");

    public async Task<PagedResult<RepairListItemDto>> ListAsync(RepairListQuery request, CancellationToken cancellationToken = default)
    {
        var query = context.Repairs.AsQueryable();

        if (request.SearchTerm is { } search)
        {
            var term = search.ToLower();
            var id = int.TryParse(search, out var parsed) ? parsed : (int?)null;
            query = query.Where(r =>
                r.Id == id ||
                r.Client.FullName.ToLower().Contains(term) ||
                r.Client.Code.ToLower().Contains(term) ||
                (r.Brand != null && r.Brand.ToLower().Contains(term)) ||
                r.Description.ToLower().Contains(term));
        }

        if (request.ClientId is { } clientId)
        {
            query = query.Where(r => r.ClientId == clientId);
        }

        if (!string.IsNullOrWhiteSpace(request.Status))
        {
            query = query.Where(r => r.Status == request.Status);
        }

        if (request.Type is { } type)
        {
            query = query.Where(r => r.Type == type);
        }

        if (request.Urgent is { } urgent)
        {
            query = query.Where(r => r.Urgent == urgent);
        }

        // Narrows within the stores the tenancy filter already allows; it can never reach another store.
        if (request.StoreId is { } storeId)
        {
            query = query.Where(r => r.StoreId == storeId);
        }

        if (!string.IsNullOrEmpty(request.Attention))
        {
            query = query.NeedingAttention(request.Attention, QuoteFollowUpService.Day(request.Today ?? DateTime.UtcNow),
                await context.GetAttentionLimitsAsync(cancellationToken), context);
        }

        return await query.ToPageAsync(request, listSort, ToListItem, cancellationToken);
    }

    public async Task<RepairDetailDto> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var repair = await LoadDetailedAsync(id, cancellationToken);
        return ToDetailDto(repair);
    }

    public async Task<RepairDetailDto> CreateAsync(UpsertRepairRequest request, CancellationToken cancellationToken = default)
    {
        _ = await context.Clients.FindAsync([request.ClientId], cancellationToken)
            ?? throw new NotFoundException(nameof(Client), request.ClientId);

        var repair = new Repair { ClientId = request.ClientId };
        await ApplyRequestAsync(repair, request, cancellationToken);

        context.Repairs.Add(repair);
        await context.SaveChangesAsync(cancellationToken);

        var reloaded = await LoadDetailedAsync(repair.Id, cancellationToken);
        return ToDetailDto(reloaded);
    }

    public async Task<RepairDetailDto> UpdateAsync(int id, UpsertRepairRequest request, CancellationToken cancellationToken = default)
    {
        var repair = await context.Repairs
            .Include(r => r.ServiceItems)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Repair), id);

        repair.EnsureUnchangedSince(request.RowVersion);

        // A retired service item the repair already has may stay on it.
        var previous = repair.ServiceItems.Select(s => s.ServiceItemId).ToList();
        context.RepairServiceItems.RemoveRange(repair.ServiceItems);
        repair.ServiceItems.Clear();

        await ApplyRequestAsync(repair, request, cancellationToken, previous);
        await context.SaveEditAsync(repair, id, context.Repairs.Where(r => r.Id == id), currentUser.Name, cancellationToken);

        var reloaded = await LoadDetailedAsync(id, cancellationToken);
        return ToDetailDto(reloaded);
    }

    public async Task ChangeStatusAsync(int id, ChangeRepairStatusRequest request, CancellationToken cancellationToken = default)
    {
        var repair = await context.Repairs.FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Repair), id);

        await context.RepairStatuses.EnsureOfferedCodeAsync(request.Status, repair.Status, "repair status", cancellationToken);
        repair.Status = request.Status;
        repair.StatusEvents.Add(new RepairStatusEvent
        {
            Status = request.Status,
            OccurredAt = DateTime.UtcNow,
            ChangedBy = currentUser.Name
        });

        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<BulkStatusChangeResult> ChangeStatusesAsync(ChangeRepairStatusesRequest request, CancellationToken cancellationToken = default)
    {
        var ids = (request.Ids ?? []).Distinct().ToList();
        if (ids.Count is 0 or > ChangeRepairStatusesRequest.MaxIds)
        {
            throw new BusinessRuleException($"Choose between 1 and {ChangeRepairStatusesRequest.MaxIds} repairs.");
        }

        if (!await context.RepairStatuses.AnyAsync(s => s.Code == request.Status && s.Active, cancellationToken))
        {
            throw new BusinessRuleException($"'{request.Status}' is not an active repair status.");
        }

        // The store filter applies: a repair of a store the caller cannot see is as missing as a deleted one.
        var repairs = await context.Repairs.Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);
        if (repairs.Count != ids.Count)
        {
            var missing = ids.Except(repairs.Select(r => r.Id)).Order();
            throw new NotFoundException(nameof(Repair), string.Join(", ", missing));
        }

        var now = DateTime.UtcNow;
        var changing = repairs.Where(r => r.Status != request.Status).ToList();
        foreach (var repair in changing)
        {
            repair.Status = request.Status;
            repair.StatusEvents.Add(new RepairStatusEvent { Status = request.Status, OccurredAt = now, ChangedBy = currentUser.Name });
        }

        await context.SaveChangesAsync(cancellationToken);
        return new BulkStatusChangeResult(changing.Count, repairs.Count - changing.Count);
    }

    public async Task<RepairScheduleEntryDto> AddScheduleEntryAsync(int id, SaveRepairScheduleEntryRequest request, CancellationToken cancellationToken = default)
    {
        var repair = await context.Repairs.FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Repair), id);

        var entry = new RepairScheduleEntry { RepairId = repair.Id, StoreId = repair.StoreId };
        context.RepairScheduleEntries.Add(entry);
        return await SaveScheduleEntryAsync(repair, entry, request, cancellationToken);
    }

    public async Task<RepairScheduleEntryDto> UpdateScheduleEntryAsync(int id, int entryId, SaveRepairScheduleEntryRequest request, CancellationToken cancellationToken = default)
    {
        var (repair, entry) = await LoadScheduleEntryAsync(id, entryId, cancellationToken);
        return await SaveScheduleEntryAsync(repair, entry, request, cancellationToken);
    }

    public async Task DeleteScheduleEntryAsync(int id, int entryId, CancellationToken cancellationToken = default)
    {
        var (_, entry) = await LoadScheduleEntryAsync(id, entryId, cancellationToken);
        context.RepairScheduleEntries.Remove(entry);
        await context.SaveChangesAsync(cancellationToken);
        await NotifyDeletedAsync([entry.Id], entry.StoreId, cancellationToken);
    }

    public async Task RescheduleVisitAsync(int visitId, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        var visit = await context.RepairScheduleEntries
            .Include(v => v.Repair).Include(v => v.Installers)
            .FirstOrDefaultAsync(v => v.Id == visitId, cancellationToken)
            ?? throw new NotFoundException(nameof(RepairScheduleEntry), visitId);

        visit.EnsureUnchangedSince(request.RowVersion);
        await SaveScheduleEntryAsync(
            visit.Repair, visit,
            new SaveRepairScheduleEntryRequest(
                VisitPlan.InstallerOf(request.InstallerIds), request.Date, visit.Notes, request.AcceptConflicts, request.Slot),
            cancellationToken);
    }

    /// <summary>Through the repair, so a visit is reached only as one of its own.</summary>
    private async Task<(Repair Repair, RepairScheduleEntry Entry)> LoadScheduleEntryAsync(int id, int entryId, CancellationToken cancellationToken)
    {
        var repair = await context.Repairs
            .Include(r => r.ScheduleEntries.Where(e => e.Id == entryId)).ThenInclude(e => e.Installers)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Repair), id);
        return (repair, repair.ScheduleEntries.SingleOrDefault(e => e.Id == entryId) ?? throw new NotFoundException(nameof(RepairScheduleEntry), entryId));
    }

    /// <summary>
    /// Saves a new or changed visit. The installer and time band it already had may stay although retired since. Someone
    /// not free at that time, or a closed day, is refused unless the request accepts it; asked again only when the time or the person changes.
    /// </summary>
    private async Task<RepairScheduleEntryDto> SaveScheduleEntryAsync(
        Repair repair, RepairScheduleEntry entry, SaveRepairScheduleEntryRequest request, CancellationToken cancellationToken)
    {
        var previous = entry.Installers.SingleOrDefault();
        await context.EnsureOfferedInstallerAsync(request.InstallerId, previous?.InstallerId, repair.StoreId, cancellationToken);
        if (request.Slot is not null)
        {
            await context.DaySlots.EnsureOfferedCodeAsync(request.Slot, entry.Slot, "day slot", cancellationToken);
        }

        await using (var plan = await context.BeginPlanningAsync(cancellationToken))
        {
            var when = PlannedTime.Of(request.Date, request.Slot, null);
            var moved = entry.Date.Date != request.Date.Date || entry.Slot != request.Slot;
            var changed = moved || previous?.InstallerId != request.InstallerId;
            if (changed)
            {
                entry.EnsureNotOver();
            }

            entry.StartOverWhenMoved(when);
            if (!request.AcceptConflicts && changed)
            {
                await context.EnsureFreeAsync(
                    request.InstallerId is { } installerId ? [installerId] : [], when, visit: true, entry.Id, newTime: moved, cancellationToken);
            }

            if (previous?.InstallerId != request.InstallerId)
            {
                entry.Installers.Clear();
                if (request.InstallerId is { } assigned)
                {
                    entry.Installers.Add(new AppointmentInstaller { InstallerId = assigned });
                }
            }
            entry.Date = request.Date;
            entry.Slot = request.Slot;
            entry.Notes = request.Notes;
            entry.Touch(currentUser.Name);
            try
            {
                await context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                throw new ConflictException("This appointment was changed by someone else — reload the repair and try again.");
            }
            await plan.CommitAsync(cancellationToken);
        }

        if (notifier is not null)
        {
            await notifier.AppointmentChangedAsync(await context.GetCalendarAppointmentAsync(entry.Id, cancellationToken), cancellationToken);
        }

        var installerName = request.InstallerId is not null
            ? await context.Installers.Where(i => i.Id == request.InstallerId).Select(i => i.Name).FirstOrDefaultAsync(cancellationToken)
            : null;

        return ToDto(entry, request.InstallerId, installerName);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var repair = await context.Repairs.FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Repair), id);

        // The register keeps every record, voided or not, and deleting would cascade to them.
        if (await context.FGasRecords.AnyAsync(f => f.RepairId == id, cancellationToken))
        {
            throw new BusinessRuleException("This repair has F-Gas records, which must be kept, so it can no longer be deleted.");
        }

        // Children (service lines, appointments, status events) cascade in the database.
        var visits = await context.RepairScheduleEntries.Where(v => v.RepairId == id).Select(v => v.Id).ToListAsync(cancellationToken);
        context.Repairs.Remove(repair);
        await context.SaveChangesAsync(cancellationToken);
        await NotifyDeletedAsync(visits, repair.StoreId, cancellationToken);

        if (storage is not null && repair.PdfPath is not null)
        {
            await storage.TryDeleteAsync(repair.PdfPath, cancellationToken);
        }
    }

    /// <summary>Takes the visits off the calendars open now.</summary>
    private async Task NotifyDeletedAsync(IEnumerable<int> visitIds, int storeId, CancellationToken cancellationToken)
    {
        if (notifier is null)
        {
            return;
        }

        foreach (var id in visitIds)
        {
            await notifier.AppointmentDeletedAsync(id, storeId, cancellationToken);
        }
    }

    private async Task<Repair> LoadDetailedAsync(int id, CancellationToken cancellationToken) =>
        await context.Repairs
            .Include(r => r.Client)
            .Include(r => r.ServiceItems).ThenInclude(s => s.ServiceItem)
            .Include(r => r.ScheduleEntries).ThenInclude(s => s.Installers).ThenInclude(i => i.Installer)
            .Include(r => r.StatusEvents)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException(nameof(Repair), id);

    private async Task ApplyRequestAsync(
        Repair repair, UpsertRepairRequest request, CancellationToken cancellationToken, IReadOnlyCollection<int>? previous = null)
    {
        await context.EnsureOfferedServiceItemsAsync(
            request.ServiceItems.Select(s => s.ServiceItemId), previous ?? [], cancellationToken);
        repair.QuoteId = request.QuoteId;
        repair.Type = request.Type;
        repair.Brand = request.Brand;
        repair.Description = request.Description;
        repair.Urgent = request.Type == Domain.Enums.RepairType.Revision ? false : request.Urgent;
        repair.Predisposed = request.Type == Domain.Enums.RepairType.Revision ? true : request.Predisposed;
        repair.AllInclusive = request.AllInclusive;
        repair.UnitCount = request.UnitCount;
        repair.SplitCount = request.SplitCount;
        repair.Rounding = request.Rounding;
        repair.InstallationDate = request.InstallationDate;
        repair.FloorPlanSketchJson = FloorPlanSketchValidator.Validate(request.FloorPlanSketch);

        foreach (var s in request.ServiceItems)
        {
            var serviceItem = await context.ServiceItems.FindAsync([s.ServiceItemId], cancellationToken)
                ?? throw new NotFoundException(nameof(ServiceItem), s.ServiceItemId);

            repair.ServiceItems.Add(new RepairServiceItem
            {
                ServiceItemId = s.ServiceItemId,
                Quantity = s.Quantity,
                UnitPrice = serviceItem.Price
            });
        }
    }

    private static decimal ComputeTotal(Repair r) =>
        r.ServiceItems.Sum(s => s.Quantity * s.UnitPrice) + r.Rounding;

    private static RepairDetailDto ToDetailDto(Repair r) => new(
        r.Id, r.Type, r.Status, r.ClientId, r.Client.FullName, r.QuoteId, r.Brand, r.Description,
        r.Urgent, r.Predisposed, r.AllInclusive, r.UnitCount, r.SplitCount, r.Rounding,
        r.InsertedAt, r.InstallationDate, r.PdfPath is not null, ComputeTotal(r),
        r.ServiceItems.Select(s => new RepairServiceItemDto(s.Id, s.ServiceItemId, s.ServiceItem.Name, s.Quantity, s.UnitPrice)).ToList(),
        r.ScheduleEntries.OrderBy(s => s.Date).ThenBy(s => s.Id).Select(ToDto).ToList(),
        r.StatusEvents.OrderBy(e => e.OccurredAt)
            .Select(e => new RepairStatusEventDto(e.Id, e.Status, e.OccurredAt, e.Notes, e.ChangedBy)).ToList(),
        FloorPlanSketchJson.Parse(r.FloorPlanSketchJson),
        r.StoreId,
        r.ConcurrencyToken.ToString());

    /// <summary>A visit has at most one installer (see <see cref="RepairScheduleEntry"/>).</summary>
    private static RepairScheduleEntryDto ToDto(RepairScheduleEntry visit)
    {
        var assigned = visit.Installers.SingleOrDefault();
        return ToDto(visit, assigned?.InstallerId, assigned?.Installer.Name);
    }

    private static RepairScheduleEntryDto ToDto(RepairScheduleEntry visit, int? installerId, string? installerName) =>
        new(visit.Id, installerId, installerName, visit.Date, visit.Notes, visit.Slot, visit.ConcurrencyToken.ToString(),
            visit.Status, visit.StatusReason, visit.StatusAt);
}
