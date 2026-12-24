using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>From when on something is behind for the current company, as its Admin sets it.</summary>
public interface IAttentionLimitsService
{
    /// <summary>The company's limits, or those every company starts with.</summary>
    Task<AttentionLimitsDto> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets them; the counts and their lists follow at once.</summary>
    Task<AttentionLimitsDto> UpdateAsync(AttentionLimitsDto request, CancellationToken cancellationToken = default);
}
