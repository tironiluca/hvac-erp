using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="ITimeBlockService"/>: an appointment with nothing but time, people and what it is for.</summary>
public class TimeBlockService(IAppDbContext context, ICurrentUser currentUser, ICalendarNotifier notifier) : ITimeBlockService
{
    public async Task<AppointmentDto> CreateAsync(SaveTimeBlockRequest request, CancellationToken cancellationToken = default)
    {
        var block = new TimeBlock { StoreId = context.Tenant.RequireStoreId(), Notes = Purpose(request.Notes) };
        await using (var plan = await context.BeginPlanningAsync(cancellationToken))
        {
            await context.PlanCrewAsync(
                block, PlannedTime.Of(request.Date, CrewPlan.RequiredSlot(request.Slot), request.HalfDays), Someone(request.InstallerIds),
                request.AcceptConflicts, currentUser.Name, cancellationToken);
            context.TimeBlocks.Add(block);
            await context.SaveChangesAsync(cancellationToken);
            await plan.CommitAsync(cancellationToken);
        }

        return await NotifyAsync(block.Id, cancellationToken);
    }

    public async Task<AppointmentDto> UpdateAsync(int id, SaveTimeBlockRequest request, CancellationToken cancellationToken = default)
    {
        var block = await LoadAsync(id, cancellationToken);
        block.EnsureUnchangedSince(request.RowVersion);
        block.Notes = Purpose(request.Notes);
        return await SaveAsync(
            block, PlannedTime.Of(request.Date, CrewPlan.RequiredSlot(request.Slot), request.HalfDays), request.InstallerIds,
            request.AcceptConflicts, cancellationToken);
    }

    public async Task<AppointmentDto> RescheduleAsync(int id, RescheduleAppointmentRequest request, CancellationToken cancellationToken = default)
    {
        var block = await LoadAsync(id, cancellationToken);
        block.EnsureUnchangedSince(request.RowVersion);
        return await SaveAsync(
            block, PlannedTime.Of(request.Date, CrewPlan.RequiredSlot(request.Slot), block.HalfDays), request.InstallerIds,
            request.AcceptConflicts, cancellationToken);
    }

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var block = await LoadAsync(id, cancellationToken);
        context.TimeBlocks.Remove(block);
        await context.SaveChangesAsync(cancellationToken);
        await notifier.AppointmentDeletedAsync(id, block.StoreId, cancellationToken);
    }

    private async Task<TimeBlock> LoadAsync(int id, CancellationToken cancellationToken) =>
        await context.TimeBlocks.Include(b => b.Installers).FirstOrDefaultAsync(b => b.Id == id, cancellationToken)
        ?? throw new NotFoundException(nameof(TimeBlock), id);

    private async Task<AppointmentDto> SaveAsync(
        TimeBlock block, PlannedTime when, List<int> installerIds, bool acceptConflicts, CancellationToken cancellationToken)
    {
        await context.SaveCrewPlanAsync(block, when, Someone(installerIds), acceptConflicts, currentUser.Name, cancellationToken);
        return await NotifyAsync(block.Id, cancellationToken);
    }

    private async Task<AppointmentDto> NotifyAsync(int id, CancellationToken cancellationToken)
    {
        var saved = await context.GetCalendarAppointmentAsync(id, cancellationToken);
        await notifier.AppointmentChangedAsync(saved, cancellationToken);
        return saved;
    }

    private static string Purpose(string? notes) =>
        AdminInput.Required(notes, TimeBlock.NotesMaxLength, "Say what the time is reserved for.");

    /// <summary>Time that is nobody's would keep nobody free.</summary>
    private static List<int> Someone(List<int>? installerIds) => installerIds is { Count: > 0 }
        ? installerIds
        : throw new BusinessRuleException("Choose whose time to reserve.");
}
