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

    /// <summary>
    /// Reads matrices from a table (<c>.xlsx</c> or CSV) and says what they change; saves them when <paramref name="apply"/>
    /// is true and no row has a problem. For each outdoor unit named, the indoor units, the combinations, the number and
    /// the source replace what was entered, each only when the file gives any.
    /// </summary>
    Task<UnitMatrixImportDto> ImportAsync(Stream file, bool apply, CancellationToken cancellationToken = default);

    /// <summary>Removes the matrix: the unit is checked on refrigerant and power again.</summary>
    Task DeleteAsync(int outdoorProductId, CancellationToken cancellationToken = default);
}
