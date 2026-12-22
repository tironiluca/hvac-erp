using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>
/// The platform administrator's editor for the structural lookups every company shares: repair and quote
/// statuses, VAT options, day slots, quote departments and duct system types. Labels, colours, order and
/// the active flag change; codes do not, and the codes the application relies on stay active.
/// </summary>
public interface IStructuralLookupService
{
    /// <summary>The kinds of lookup the editor covers, as they appear in its URLs.</summary>
    IReadOnlyList<string> Kinds { get; }

    /// <summary>Every row of <paramref name="kind"/>, retired ones included, in their order. 404 for an unknown kind.</summary>
    Task<List<StructuralLookupDto>> ListAsync(string kind, CancellationToken cancellationToken = default);

    /// <summary>Edits one row. 404 for an unknown kind or code; 400 for invalid text or colour, or for retiring a required code.</summary>
    Task<StructuralLookupDto> UpdateAsync(string kind, string code, UpdateStructuralLookupRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a refrigerant, last in the list: the one structural lookup whose rows the application never
    /// names. 400 for a designation, label or potential that does not hold, 409 when it is already there.
    /// </summary>
    Task<StructuralLookupDto> CreateRefrigerantAsync(CreateRefrigerantRequest request, CancellationToken cancellationToken = default);
}
