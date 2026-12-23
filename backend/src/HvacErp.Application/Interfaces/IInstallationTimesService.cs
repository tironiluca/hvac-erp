using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>How long the company's installations take, and what that makes of a quote.</summary>
public interface IInstallationTimesService
{
    /// <summary>The company's hours; all zero when it has not entered any.</summary>
    Task<InstallationTimesDto> GetAsync(CancellationToken cancellationToken = default);

    /// <summary>Sets the company's hours. Appointments already planned stay as they are.</summary>
    Task<InstallationTimesDto> UpdateAsync(InstallationTimesDto request, CancellationToken cancellationToken = default);

    /// <summary>How long the installation of a quote takes.</summary>
    Task<InstallationEstimateDto> EstimateAsync(int quoteId, CancellationToken cancellationToken = default);
}
