using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>Which indoor units each outdoor one takes: the Admin enters it, the quote wizard reads it, saving and confirming a quote check it.</summary>
public interface IUnitMatrixService
{
    /// <summary>The outdoor units that have a matrix, by brand and model.</summary>
    Task<List<UnitMatrixListItemDto>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>What an outdoor unit takes; no indoor units when it has no matrix.</summary>
    Task<UnitMatrixDto> GetAsync(int outdoorProductId, CancellationToken cancellationToken = default);

    /// <summary>Sets what an outdoor unit takes, replacing what was entered before.</summary>
    Task<UnitMatrixDto> UpdateAsync(int outdoorProductId, UpdateUnitMatrixRequest request, CancellationToken cancellationToken = default);

    /// <summary>Removes the matrix: the unit is checked on refrigerant and power again.</summary>
    Task DeleteAsync(int outdoorProductId, CancellationToken cancellationToken = default);
}
