using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>
/// The company's catalogue for its Admin: product types, service items, extra types, incentive
/// schemes and price lists (products: <see cref="IProductAdminService"/>). Every change is audited; deletes are refused
/// while a record names the entry.
/// </summary>
public interface ICatalogueService
{
    /// <summary>A page of product types (sort <c>name</c>; search name, description), each with how many service items it classifies.</summary>
    Task<PagedResult<ProductTypeAdminDto>> ListProductTypesAsync(PageRequest query, CancellationToken cancellationToken = default);
    /// <summary>Adds a product type; <see cref="Common.ConflictException"/> when the name is taken.</summary>
    Task<ProductTypeAdminDto> CreateProductTypeAsync(UpsertProductTypeRequest request, CancellationToken cancellationToken = default);
    /// <summary>Edits a product type; <see cref="Common.ConflictException"/> when the name is taken.</summary>
    Task<ProductTypeAdminDto> UpdateProductTypeAsync(int id, UpsertProductTypeRequest request, CancellationToken cancellationToken = default);
    /// <summary>Deletes a product type no service item names; <see cref="Common.ConflictException"/> otherwise.</summary>
    Task DeleteProductTypeAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A page of service items (sort <c>name</c>, <c>price</c>, <c>code</c>; filter <c>active</c>; search name, code, description).</summary>
    Task<PagedResult<ServiceItemDto>> ListServiceItemsAsync(ReferenceListQuery query, CancellationToken cancellationToken = default);
    /// <summary>Adds a service item (never one the pricing engine reads: those come with the company).</summary>
    Task<ServiceItemDto> CreateServiceItemAsync(UpsertServiceItemRequest request, CancellationToken cancellationToken = default);
    /// <summary>Edits or retires a service item. A row the pricing engine reads keeps its code and cannot be retired.</summary>
    Task<ServiceItemDto> UpdateServiceItemAsync(int id, UpsertServiceItemRequest request, CancellationToken cancellationToken = default);
    /// <summary>Deletes a service item no quote or repair names and the pricing engine does not read.</summary>
    Task DeleteServiceItemAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A page of extra types (sort <c>sortOrder</c>, <c>label</c>, <c>code</c>, <c>defaultPrice</c>; filter <c>active</c>; search label, code).</summary>
    Task<PagedResult<ExtraTypeDto>> ListExtraTypesAsync(ReferenceListQuery query, CancellationToken cancellationToken = default);
    /// <summary>Adds an extra type with an upper-case code, unique in the company.</summary>
    Task<ExtraTypeDto> CreateExtraTypeAsync(UpsertExtraTypeRequest request, CancellationToken cancellationToken = default);
    /// <summary>Edits or retires an extra type; its code cannot change.</summary>
    Task<ExtraTypeDto> UpdateExtraTypeAsync(int id, UpsertExtraTypeRequest request, CancellationToken cancellationToken = default);
    /// <summary>Deletes an extra type no quote names; <see cref="Common.ConflictException"/> otherwise.</summary>
    Task DeleteExtraTypeAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A page of incentive schemes (sort <c>sortOrder</c>, <c>label</c>, <c>code</c>, <c>kind</c>; filter <c>active</c>; search label, code), each with how many quotes carry it.</summary>
    Task<PagedResult<IncentiveSchemeAdminDto>> ListIncentiveSchemesAsync(ReferenceListQuery query, CancellationToken cancellationToken = default);
    /// <summary>Adds an incentive scheme with an upper-case code, unique in the company, and the parameters its kind needs.</summary>
    Task<IncentiveSchemeAdminDto> CreateIncentiveSchemeAsync(UpsertIncentiveSchemeRequest request, CancellationToken cancellationToken = default);
    /// <summary>Edits or retires an incentive scheme. Its code and kind cannot change, nor the share of an invoice discount a quote carries.</summary>
    Task<IncentiveSchemeAdminDto> UpdateIncentiveSchemeAsync(int id, UpsertIncentiveSchemeRequest request, CancellationToken cancellationToken = default);
    /// <summary>Deletes an incentive scheme no quote carries; <see cref="Common.ConflictException"/> otherwise.</summary>
    Task DeleteIncentiveSchemeAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A page of price lists (sort <c>description</c>; search description), each with its discount ladder and product count.</summary>
    Task<PagedResult<PriceListAdminDto>> ListPriceListsAsync(PageRequest query, CancellationToken cancellationToken = default);
    /// <summary>Adds a price list with its discount ladder.</summary>
    Task<PriceListAdminDto> CreatePriceListAsync(UpsertPriceListRequest request, CancellationToken cancellationToken = default);
    /// <summary>Edits a price list and replaces its discount ladder, rewriting the rungs in place.</summary>
    Task<PriceListAdminDto> UpdatePriceListAsync(int id, UpsertPriceListRequest request, CancellationToken cancellationToken = default);
    /// <summary>Deletes a price list no product uses; <see cref="Common.ConflictException"/> otherwise.</summary>
    Task DeletePriceListAsync(int id, CancellationToken cancellationToken = default);
}
