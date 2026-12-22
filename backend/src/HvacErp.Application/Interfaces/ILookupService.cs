using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>Read-only lookup data feeding dropdowns across the Quotes/Repairs/Installations modules.</summary>
public interface ILookupService
{
    /// <summary>Installers with crew numbers.</summary>
    Task<List<InstallerDto>> GetInstallersAsync(CancellationToken cancellationToken = default);
    /// <summary>Sales operators / agents.</summary>
    Task<List<OperatorDto>> GetOperatorsAsync(CancellationToken cancellationToken = default);
    /// <summary>Client marketing sources.</summary>
    Task<List<ClientSourceDto>> GetClientSourcesAsync(CancellationToken cancellationToken = default);
    /// <summary>Product type classification.</summary>
    Task<List<ProductTypeDto>> GetProductTypesAsync(CancellationToken cancellationToken = default);
    /// <summary>Labour / consumables price list.</summary>
    Task<List<ServiceItemDto>> GetServiceItemsAsync(CancellationToken cancellationToken = default);
    /// <summary>Active extra-work types in display order.</summary>
    Task<List<ExtraTypeDto>> GetExtraTypesAsync(CancellationToken cancellationToken = default);
    /// <summary>Active incentive schemes (tax incentives, fees, invoice discounts, line options) in display order.</summary>
    Task<List<IncentiveSchemeDto>> GetIncentiveSchemesAsync(CancellationToken cancellationToken = default);
    /// <summary>Product price lists.</summary>
    Task<List<ProductPriceListDto>> GetProductPriceListsAsync(CancellationToken cancellationToken = default);

    /// <summary>VAT schemes with blend shape and multipliers, retired ones included (<c>Active</c> false).</summary>
    Task<List<VatOptionDto>> GetVatOptionsAsync(CancellationToken cancellationToken = default);
    /// <summary>Repair states in their order, retired ones included.</summary>
    Task<List<RepairStatusDto>> GetRepairStatusesAsync(CancellationToken cancellationToken = default);
    /// <summary>Quote lifecycle milestones, retired ones included.</summary>
    Task<List<LookupItemDto>> GetQuoteStatusesAsync(CancellationToken cancellationToken = default);
    /// <summary>Ducted-system product lines, retired ones included.</summary>
    Task<List<LookupItemDto>> GetDuctSystemTypesAsync(CancellationToken cancellationToken = default);
    /// <summary>Quote origin desks, retired ones included.</summary>
    Task<List<LookupItemDto>> GetQuoteDepartmentsAsync(CancellationToken cancellationToken = default);
    /// <summary>Installation time bands, retired ones included.</summary>
    Task<List<LookupItemDto>> GetDaySlotsAsync(CancellationToken cancellationToken = default);

    /// <summary>The refrigerants with their global warming potential, retired ones included.</summary>
    Task<List<RefrigerantDto>> GetRefrigerantsAsync(CancellationToken cancellationToken = default);

    /// <summary>The kinds of F-Gas record, retired ones included.</summary>
    Task<List<FGasRecordTypeDto>> GetFGasRecordTypesAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Catalogue units for a picker: searched and bounded, or loaded by id (see <see cref="ProductLookupQuery"/>).
    /// The whole catalogue is never returned at once, so a large one costs a page, not a download.
    /// </summary>
    Task<List<ProductDto>> GetProductsAsync(ProductLookupQuery request, CancellationToken cancellationToken = default);
}
