using HvacErp.Domain.Entities;

namespace HvacErp.Application.Interfaces;

/// <summary>
/// Ports the legacy InsPrev.vb pricing engine: unit-compatibility validation plus the
/// machines/installation/VAT-blended pricing formula. Mutates and prices the quote's
/// MachinesPrice/InstallationPrice/FinalPrice — call after Products/DuctedUnits/ServiceItems
/// are attached to the quote (whether new or already tracked by the DbContext).
/// </summary>
public interface IQuotePricingService
{
    /// <summary>Validates unit compatibility and sets the quote's machines / installation / final / SF prices.</summary>
    /// <param name="quote">The quote, with its lines.</param>
    /// <param name="carriedUnits">
    /// The units are another quote's: its outdoor unit's matrix may have been entered since, and must not stop the
    /// revision that puts them right. It is checked when the copy is edited or confirmed.
    /// </param>
    /// <param name="cancellationToken">Cancels the call.</param>
    Task PriceAsync(Quote quote, bool carriedUnits = false, CancellationToken cancellationToken = default);
}
