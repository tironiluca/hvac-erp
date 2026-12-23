using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Scheduling;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IInstallationTimesService"/> over EF Core (the tenant filter keeps other companies out).</summary>
public class InstallationTimesService(IAppDbContext context, ICurrentUser currentUser) : IInstallationTimesService
{
    /// <inheritdoc />
    public async Task<InstallationTimesDto> GetAsync(CancellationToken cancellationToken = default) =>
        ToDto(await context.InstallationTimes.AsNoTracking().FirstOrDefaultAsync(cancellationToken) ?? new InstallationTimes());

    /// <inheritdoc />
    public async Task<InstallationTimesDto> UpdateAsync(InstallationTimesDto request, CancellationToken cancellationToken = default)
    {
        var times = await context.InstallationTimes.FirstOrDefaultAsync(cancellationToken);
        if (times is null)
        {
            context.InstallationTimes.Add(times = new InstallationTimes());
        }

        times.OutdoorUnitHours = Hours(request.OutdoorUnitHours, "hours of an outdoor unit");
        times.IndoorUnitHours = Hours(request.IndoorUnitHours, "hours of an indoor unit");
        times.PreparedIndoorUnitHours = request.PreparedIndoorUnitHours is { } prepared
            ? Hours(prepared, "hours of an indoor unit on a prepared system")
            : null;
        times.AirOutletHours = Hours(request.AirOutletHours, "hours of an air outlet");
        times.HoursPerDay = AdminInput.Positive(request.HoursPerDay, "working hours of a day") is var day and <= 24
            ? day
            : throw new BusinessRuleException("A day has at most 24 working hours.");
        times.UpdatedAt = DateTime.UtcNow;
        times.UpdatedBy = currentUser.Name;
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(times);
    }

    /// <inheritdoc />
    public async Task<InstallationEstimateDto> EstimateAsync(int quoteId, CancellationToken cancellationToken = default)
    {
        if (!await context.Quotes.AnyAsync(q => q.Id == quoteId, cancellationToken))
        {
            throw new NotFoundException(nameof(Quote), quoteId);
        }

        var estimate = (await context.EstimateInstallationsAsync([quoteId], cancellationToken)).GetValueOrDefault(quoteId);
        return new InstallationEstimateDto(estimate?.Hours, estimate?.HalfDays);
    }

    /// <summary>A crew's hours for one piece of work: none or more, to two decimals, within reason.</summary>
    internal static decimal Hours(decimal value, string what) =>
        AdminInput.Figure(AdminInput.NotNegative(value, what), what) is var hours and <= InstallationTimes.MaxHours
            ? hours
            : throw new BusinessRuleException($"The {what} are at most {InstallationTimes.MaxHours:0}.");

    private static InstallationTimesDto ToDto(InstallationTimes t) =>
        new(t.OutdoorUnitHours, t.IndoorUnitHours, t.PreparedIndoorUnitHours, t.AirOutletHours, t.HoursPerDay);
}
