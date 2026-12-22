using HvacErp.Application.Common;
using HvacErp.Application.Dtos;

namespace HvacErp.Application.Interfaces;

/// <summary>
/// The products of the company's catalogue for its Admin: every field, a photo, and retiring what is no
/// longer sold. Every change is audited; a product a quote names cannot be deleted.
/// </summary>
public interface IProductAdminService
{
    /// <summary>A page of products (sort <c>brand</c>, <c>model</c>, <c>price</c>, <c>stock</c>; filters <c>active</c>, <c>category</c>, <c>priceListId</c>; every word of the search in the brand, the model or the EAN).</summary>
    Task<PagedResult<ProductAdminDto>> ListAsync(ProductListQuery query, CancellationToken cancellationToken = default);

    /// <summary>What the product cost over time, newest first: the prices now and each earlier set, with when they were set and by whom.</summary>
    Task<List<ProductPriceDto>> GetPricesAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Adds a product; <see cref="ConflictException"/> when its price list already has that brand and model.</summary>
    Task<ProductAdminDto> CreateAsync(UpsertProductRequest request, CancellationToken cancellationToken = default);

    /// <summary>Edits or retires a product. A saved quote keeps its prices until it is saved again.</summary>
    Task<ProductAdminDto> UpdateAsync(int id, UpsertProductRequest request, CancellationToken cancellationToken = default);

    /// <summary>Deletes a product no quote names, and its photo; <see cref="ConflictException"/> otherwise.</summary>
    Task DeleteAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>Stores <paramref name="content"/> as the product's photo, replacing the one it has. Only an image every browser shows is accepted, told by its bytes.</summary>
    Task<ProductAdminDto> SetPhotoAsync(int id, Stream content, CancellationToken cancellationToken = default);

    /// <summary>Removes the product's photo, if it has one.</summary>
    Task<ProductAdminDto> RemovePhotoAsync(int id, CancellationToken cancellationToken = default);

    /// <summary>A link to the product's photo that works for <see cref="DocumentLinks.Lifetime"/>; <see cref="NotFoundException"/> when it has none.</summary>
    Task<string> GetPhotoUrlAsync(int id, CancellationToken cancellationToken = default);
}
