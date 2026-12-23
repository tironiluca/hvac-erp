using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IDayOffService"/>.</summary>
public class DayOffService(IAppDbContext context, ICurrentUser currentUser) : IDayOffService
{
    private static readonly ListSort<DayOff> Sort = new ListSort<DayOff>(d => d.Id, "firstDay")
        .Add("firstDay", d => d.FirstDay)
        .Add("lastDay", d => d.LastDay);

    public Task<List<DayOffDto>> GetCalendarAsync(DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        CalendarAppointments.EnsureWindow(from, to);
        return context.GetDaysOffAsync(from, to, installerIds: null, cancellationToken);
    }

    public Task<PagedResult<DayOffDto>> ListAsync(DayOffQuery request, CancellationToken cancellationToken = default)
    {
        var query = context.DaysOff.AsNoTracking();
        if (request.SearchTerm is { } search)
        {
            var term = search.ToLower();
            query = query.Where(d =>
                (d.Name != null && d.Name.ToLower().Contains(term)) || (d.Installer != null && d.Installer.Name.ToLower().Contains(term)));
        }

        if (request.InstallerId is { } installerId)
        {
            query = query.Where(d => d.InstallerId == installerId);
        }

        if (request.From is { } from)
        {
            var day = DaysOff.Day(from);
            query = query.Where(d => d.EveryYear || d.LastDay >= day);
        }

        return query.ToPageAsync(request, Sort, DaysOff.ToDto, cancellationToken);
    }

    public async Task<DayOffDto> CreateAsync(SaveDayOffRequest request, CancellationToken cancellationToken = default)
    {
        var entry = new DayOff();
        context.DaysOff.Add(entry);
        return await SaveAsync(entry, request, isNew: true, cancellationToken);
    }

    public async Task<DayOffDto> UpdateAsync(int id, SaveDayOffRequest request, CancellationToken cancellationToken = default) =>
        await SaveAsync(await LoadAsync(id, cancellationToken), request, isNew: false, cancellationToken);

    public async Task DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        context.DaysOff.Remove(await LoadAsync(id, cancellationToken));
        await context.SaveChangesAsync(cancellationToken);
    }

    private async Task<DayOff> LoadAsync(int id, CancellationToken cancellationToken) =>
        await context.DaysOff.FirstOrDefaultAsync(d => d.Id == id, cancellationToken) ?? throw new NotFoundException(nameof(DayOff), id);

    private async Task<DayOffDto> SaveAsync(DayOff entry, SaveDayOffRequest request, bool isNew, CancellationToken cancellationToken)
    {
        var (firstDay, lastDay) = Days(request);
        var name = NameOf(request);
        await context.EnsureOfferedInstallerAsync(request.InstallerId, entry.InstallerId, storeId: null, cancellationToken);

        await using (var plan = await context.BeginPlanningAsync(cancellationToken))
        {
            var changed = isNew || entry.InstallerId != request.InstallerId
                || entry.FirstDay != firstDay || entry.LastDay != lastDay || entry.Slot != request.Slot;
            if (request is { AcceptConflicts: false, InstallerId: { } installerId } && changed)
            {
                await context.EnsureNotBookedAsync([installerId], DaysOff.TimeOf(firstDay, lastDay, request.Slot), cancellationToken);
            }

            entry.InstallerId = request.InstallerId;
            entry.Name = name;
            entry.FirstDay = firstDay;
            entry.LastDay = lastDay;
            entry.Slot = request.Slot;
            entry.EveryYear = request.EveryYear;
            entry.UpdatedAt = DateTime.UtcNow;
            entry.UpdatedBy = currentUser.Name;
            await context.SaveChangesAsync(cancellationToken);
            await plan.CommitAsync(cancellationToken);
        }

        return await context.DaysOff.Where(d => d.Id == entry.Id).Select(DaysOff.ToDto).FirstAsync(cancellationToken);
    }

    private static (DateTime First, DateTime Last) Days(SaveDayOffRequest request)
    {
        if (request.FirstDay == default)
        {
            throw new BusinessRuleException("Say which day is off.");
        }

        var first = DaysOff.Day(request.FirstDay);
        var last = DaysOff.Day(request.LastDay ?? request.FirstDay);
        if (last < first)
        {
            throw new BusinessRuleException("The last day off is before the first.");
        }

        if ((last - first).Days >= DayOff.MaxDays)
        {
            throw new BusinessRuleException($"Days off are at most {DayOff.MaxDays} days in a row.");
        }

        return request.Slot switch
        {
            null => (first, last),
            not (DaySlotCodes.Morning or DaySlotCodes.Afternoon) => throw new BusinessRuleException("Only a morning or an afternoon can be off instead of the whole day."),
            _ when first != last => throw new BusinessRuleException("A morning or an afternoon off is on a single day."),
            _ => (first, last),
        };
    }

    /// <summary>A closure says what it is. Leave does not: why someone is away can be about their health.</summary>
    private static string? NameOf(SaveDayOffRequest request)
    {
        if (request.InstallerId is null)
        {
            return AdminInput.Required(request.Name, DayOff.NameMaxLength, "Name the holiday, or say why the company is closed.");
        }

        if (request.EveryYear)
        {
            throw new BusinessRuleException("Only a holiday of the whole company comes back every year.");
        }

        return string.IsNullOrWhiteSpace(request.Name) ? null : throw new BusinessRuleException("Leave is entered without a reason.");
    }
}
