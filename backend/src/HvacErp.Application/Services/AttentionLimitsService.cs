using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

/// <summary>Default <see cref="IAttentionLimitsService"/> over EF Core (the tenant filter keeps other companies out).</summary>
public class AttentionLimitsService(IAppDbContext context, ICurrentUser currentUser) : IAttentionLimitsService
{
    /// <inheritdoc />
    public async Task<AttentionLimitsDto> GetAsync(CancellationToken cancellationToken = default) =>
        ToDto(await context.GetAttentionLimitsAsync(cancellationToken));

    /// <inheritdoc />
    public async Task<AttentionLimitsDto> UpdateAsync(AttentionLimitsDto request, CancellationToken cancellationToken = default)
    {
        var limits = await context.AttentionLimits.FirstOrDefaultAsync(cancellationToken);
        if (limits is null)
        {
            context.AttentionLimits.Add(limits = new AttentionLimits());
        }

        limits.IdleQuoteDays = Within(request.IdleQuoteDays, AttentionLimits.MaxDays, "days without news of a quote");
        limits.QuoteDays = Within(request.QuoteDays, AttentionLimits.MaxDays, "days of an old quote");
        if (limits.QuoteDays <= limits.IdleQuoteDays)
        {
            throw new BusinessRuleException("A quote must count for more days than it takes to be without news.");
        }

        limits.AppointmentDays = Within(request.AppointmentDays, AttentionLimits.MaxDays, "days back of an appointment");
        limits.StalledExportHours = Within(request.StalledExportHours, AttentionLimits.MaxHours, "hours of a waiting order");
        limits.UpdatedAt = DateTime.UtcNow;
        limits.UpdatedBy = currentUser.Name;
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(limits);
    }

    private static int Within(int value, int most, string what) =>
        value >= 1 && value <= most ? value : throw new BusinessRuleException($"The {what} are from 1 to {most}.");

    private static AttentionLimitsDto ToDto(AttentionLimits l) =>
        new(l.IdleQuoteDays, l.QuoteDays, l.AppointmentDays, l.StalledExportHours);
}
