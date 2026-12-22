using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Api.Authorization;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>
/// The company's catalogue for its Admin (<c>/api/admin/…</c>): product types, service items, extra
/// types, incentive schemes and price lists with their discount ladder. Lists are paged; an entry a
/// record names cannot be deleted, and service items, extra types and incentive schemes are retired
/// (<c>active</c> false) instead. The quote and repair forms read the same entries through
/// <c>/api/lookups</c>.
/// </summary>
[ApiController]
[Authorize(Policy = Policies.AdminOnly)]
[Route("api/admin")]
public class CatalogueController(ICatalogueService catalogue) : ControllerBase
{
    /// <summary>A page of product types: sort <c>name</c>; search name and description. Each carries how many service items it classifies.</summary>
    [HttpGet("product-types")]
    public async Task<ActionResult<PagedResult<ProductTypeAdminDto>>> ListProductTypes([FromQuery] PageRequest query, CancellationToken cancellationToken) =>
        Ok(await catalogue.ListProductTypesAsync(query, cancellationToken));

    /// <summary>Adds a product type. 409 when the name is taken.</summary>
    [HttpPost("product-types")]
    public async Task<ActionResult<ProductTypeAdminDto>> CreateProductType(UpsertProductTypeRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.CreateProductTypeAsync(request, cancellationToken));

    /// <summary>Edits a product type. 409 when the name is taken.</summary>
    [HttpPut("product-types/{id:int}")]
    public async Task<ActionResult<ProductTypeAdminDto>> UpdateProductType(int id, UpsertProductTypeRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.UpdateProductTypeAsync(id, request, cancellationToken));

    /// <summary>Deletes a product type no service item names; 409 otherwise.</summary>
    [HttpDelete("product-types/{id:int}")]
    public async Task<IActionResult> DeleteProductType(int id, CancellationToken cancellationToken)
    {
        await catalogue.DeleteProductTypeAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>A page of service items: sort <c>name</c> (default), <c>price</c>, <c>code</c>; filter <c>active</c>; search name, code, description.</summary>
    [HttpGet("service-items")]
    public async Task<ActionResult<PagedResult<ServiceItemDto>>> ListServiceItems([FromQuery] ReferenceListQuery query, CancellationToken cancellationToken) =>
        Ok(await catalogue.ListServiceItemsAsync(query, cancellationToken));

    /// <summary>Adds a service item. 409 when the name is taken.</summary>
    [HttpPost("service-items")]
    public async Task<ActionResult<ServiceItemDto>> CreateServiceItem(UpsertServiceItemRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.CreateServiceItemAsync(request, cancellationToken));

    /// <summary>Edits a service item, or retires it (<c>active</c> false). 409 when the name is taken; 400 when retiring a row the quote pricing reads (with a <c>code</c>).</summary>
    [HttpPut("service-items/{id:int}")]
    public async Task<ActionResult<ServiceItemDto>> UpdateServiceItem(int id, UpsertServiceItemRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.UpdateServiceItemAsync(id, request, cancellationToken));

    /// <summary>Deletes a service item no quote or repair names; 409 otherwise, 400 for a row the quote pricing reads.</summary>
    [HttpDelete("service-items/{id:int}")]
    public async Task<IActionResult> DeleteServiceItem(int id, CancellationToken cancellationToken)
    {
        await catalogue.DeleteServiceItemAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>A page of extra types: sort <c>sortOrder</c> (default), <c>label</c>, <c>code</c>, <c>defaultPrice</c>; filter <c>active</c>; search label and code.</summary>
    [HttpGet("extra-types")]
    public async Task<ActionResult<PagedResult<ExtraTypeDto>>> ListExtraTypes([FromQuery] ReferenceListQuery query, CancellationToken cancellationToken) =>
        Ok(await catalogue.ListExtraTypesAsync(query, cancellationToken));

    /// <summary>Adds an extra type. 409 when the code or label is taken.</summary>
    [HttpPost("extra-types")]
    public async Task<ActionResult<ExtraTypeDto>> CreateExtraType(UpsertExtraTypeRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.CreateExtraTypeAsync(request, cancellationToken));

    /// <summary>Edits an extra type, or retires it (<c>active</c> false). Its code is fixed (400 when changed); 409 when the label is taken.</summary>
    [HttpPut("extra-types/{id:int}")]
    public async Task<ActionResult<ExtraTypeDto>> UpdateExtraType(int id, UpsertExtraTypeRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.UpdateExtraTypeAsync(id, request, cancellationToken));

    /// <summary>Deletes an extra type no quote names; 409 otherwise.</summary>
    [HttpDelete("extra-types/{id:int}")]
    public async Task<IActionResult> DeleteExtraType(int id, CancellationToken cancellationToken)
    {
        await catalogue.DeleteExtraTypeAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>A page of incentive schemes: sort <c>sortOrder</c> (default), <c>label</c>, <c>code</c>, <c>kind</c>; filter <c>active</c>; search label and code. Each carries how many quotes have it.</summary>
    [HttpGet("incentive-schemes")]
    public async Task<ActionResult<PagedResult<IncentiveSchemeAdminDto>>> ListIncentiveSchemes([FromQuery] ReferenceListQuery query, CancellationToken cancellationToken) =>
        Ok(await catalogue.ListIncentiveSchemesAsync(query, cancellationToken));

    /// <summary>Adds an incentive scheme. 400 when a parameter its kind needs is missing or out of range; 409 when the code or label is taken.</summary>
    [HttpPost("incentive-schemes")]
    public async Task<ActionResult<IncentiveSchemeAdminDto>> CreateIncentiveScheme(UpsertIncentiveSchemeRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.CreateIncentiveSchemeAsync(request, cancellationToken));

    /// <summary>
    /// Edits an incentive scheme, or retires it (<c>active</c> false). Quotes priced from now on use the new
    /// parameters. Its code and kind are fixed (400 when changed); 409 when the label is taken, or when
    /// changing the customer's share of an invoice discount a quote carries.
    /// </summary>
    [HttpPut("incentive-schemes/{id:int}")]
    public async Task<ActionResult<IncentiveSchemeAdminDto>> UpdateIncentiveScheme(int id, UpsertIncentiveSchemeRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.UpdateIncentiveSchemeAsync(id, request, cancellationToken));

    /// <summary>Deletes an incentive scheme no quote carries; 409 otherwise.</summary>
    [HttpDelete("incentive-schemes/{id:int}")]
    public async Task<IActionResult> DeleteIncentiveScheme(int id, CancellationToken cancellationToken)
    {
        await catalogue.DeleteIncentiveSchemeAsync(id, cancellationToken);
        return NoContent();
    }

    /// <summary>A page of price lists: sort <c>description</c>; search description. Each carries its discount ladder and how many products use it.</summary>
    [HttpGet("price-lists")]
    public async Task<ActionResult<PagedResult<PriceListAdminDto>>> ListPriceLists([FromQuery] PageRequest query, CancellationToken cancellationToken) =>
        Ok(await catalogue.ListPriceListsAsync(query, cancellationToken));

    /// <summary>Adds a price list with its discount ladder. 409 when the description is taken.</summary>
    [HttpPost("price-lists")]
    public async Task<ActionResult<PriceListAdminDto>> CreatePriceList(UpsertPriceListRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.CreatePriceListAsync(request, cancellationToken));

    /// <summary>Edits a price list and replaces its discount ladder. New figures apply to quotes priced from now on. 409 when the description is taken.</summary>
    [HttpPut("price-lists/{id:int}")]
    public async Task<ActionResult<PriceListAdminDto>> UpdatePriceList(int id, UpsertPriceListRequest request, CancellationToken cancellationToken) =>
        Ok(await catalogue.UpdatePriceListAsync(id, request, cancellationToken));

    /// <summary>Deletes a price list no product uses; 409 otherwise.</summary>
    [HttpDelete("price-lists/{id:int}")]
    public async Task<IActionResult> DeletePriceList(int id, CancellationToken cancellationToken)
    {
        await catalogue.DeletePriceListAsync(id, cancellationToken);
        return NoContent();
    }
}
