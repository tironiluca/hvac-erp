using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// The products of the company's catalogue for its Admin (<c>/api/admin/products</c>): every field and
/// a photo. A product a quote names is retired (<c>active</c> false), not deleted. The quote wizard
/// searches the active ones through <c>/api/lookups/products</c>.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/admin/products")]
public class ProductsController(IProductAdminService products) : ControllerBase
{
    /// <summary>A page of products: sort <c>brand</c> (default, then model), <c>model</c>, <c>price</c>, <c>stock</c>; filters <c>active</c>, <c>category</c>, <c>priceListId</c>; every word of the search must be in the brand, the model or the EAN.</summary>
    [HttpGet]
    public async Task<ActionResult<PagedResult<ProductAdminDto>>> List([FromQuery] ProductListQuery query, CancellationToken cancellationToken) =>
        Ok(await products.ListAsync(query, cancellationToken));

    /// <summary>Adds a product. 409 when its price list already has that brand and model.</summary>
    [HttpPost]
    public async Task<ActionResult<ProductAdminDto>> Create(UpsertProductRequest request, CancellationToken cancellationToken) =>
        Ok(await products.CreateAsync(request, cancellationToken));

    /// <summary>Edits a product, or retires it (<c>active</c> false). Saved quotes keep their prices until they are saved again. 409 when its price list already has that brand and model.</summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<ProductAdminDto>> Update(int id, UpsertProductRequest request, CancellationToken cancellationToken) =>
        Ok(await products.UpdateAsync(id, request, cancellationToken));

    /// <summary>Deletes a product no quote names, with its photo; 409 otherwise.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        await products.DeleteAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>What the product cost over time, newest first: the prices now, then each earlier set, with when they were set and by whom.</summary>
    [HttpGet("{id:int}/prices")]
    public async Task<ActionResult<List<ProductPriceDto>>> GetPrices(int id, CancellationToken cancellationToken) =>
        Ok(await products.GetPricesAsync(id, cancellationToken));

    /// <summary>A link to the product's photo that works for a few minutes; 404 when it has none.</summary>
    [HttpGet("{id:int}/photo/url")]
    public async Task<ActionResult<DocumentUrlDto>> GetPhotoUrl(int id, CancellationToken cancellationToken) =>
        Ok(new DocumentUrlDto(await products.GetPhotoUrlAsync(id, cancellationToken)));

    /// <summary>Sets the product's photo (JPEG, PNG or WebP, 5 MB max), replacing the one it has. The type is read from the file's bytes; anything else is a 400.</summary>
    [HttpPut("{id:int}/photo")]
    [RequestSizeLimit(6_000_000)]
    public async Task<ActionResult<ProductAdminDto>> SetPhoto(int id, IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        return Ok(await products.SetPhotoAsync(id, stream, cancellationToken));
    }

    /// <summary>Removes the product's photo from it and from storage.</summary>
    [HttpDelete("{id:int}/photo")]
    public async Task<ActionResult<ProductAdminDto>> RemovePhoto(int id, CancellationToken cancellationToken) =>
        Ok(await products.RemovePhotoAsync(id, cancellationToken));
}
