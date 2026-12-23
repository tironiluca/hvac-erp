using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;

namespace HvacErp.Api.Controllers;

/// <summary>Read-only reference data for the SPA's dropdowns and price preview (<c>/api/lookups/*</c>).</summary>
[ApiController]
[Authorize]
[Route("api/lookups")]
public class LookupsController(ILookupService lookups, IUnitMatrixService matrices) : ControllerBase
{
    /// <summary>Installers and their crews, retired ones included (<c>active</c> false): offer only active ones, of the record's store or of every store (<c>storeId</c> null), for a new choice.</summary>
    [HttpGet("installers")]
    public async Task<ActionResult<List<InstallerDto>>> GetInstallers(CancellationToken cancellationToken) =>
        Ok(await lookups.GetInstallersAsync(cancellationToken));

    /// <summary>Sales operators / agents, retired ones included (<c>active</c> false).</summary>
    [HttpGet("operators")]
    public async Task<ActionResult<List<OperatorDto>>> GetOperators(CancellationToken cancellationToken) =>
        Ok(await lookups.GetOperatorsAsync(cancellationToken));

    /// <summary>How a client found the business (marketing source), retired ones included (<c>active</c> false).</summary>
    [HttpGet("client-sources")]
    public async Task<ActionResult<List<ClientSourceDto>>> GetClientSources(CancellationToken cancellationToken) =>
        Ok(await lookups.GetClientSourcesAsync(cancellationToken));

    /// <summary>Product type classification.</summary>
    [HttpGet("product-types")]
    public async Task<ActionResult<List<ProductTypeDto>>> GetProductTypes(CancellationToken cancellationToken) =>
        Ok(await lookups.GetProductTypesAsync(cancellationToken));

    /// <summary>Labour / consumables price list, retired items included (<c>active</c> false).</summary>
    [HttpGet("service-items")]
    public async Task<ActionResult<List<ServiceItemDto>>> GetServiceItems(CancellationToken cancellationToken) =>
        Ok(await lookups.GetServiceItemsAsync(cancellationToken));

    /// <summary>Extra-work line types a quote can include, with default prices; retired ones included (<c>active</c> false).</summary>
    [HttpGet("extra-types")]
    public async Task<ActionResult<List<ExtraTypeDto>>> GetExtraTypes(CancellationToken cancellationToken) =>
        Ok(await lookups.GetExtraTypesAsync(cancellationToken));

    /// <summary>Incentive schemes a quote can carry, with their calculation parameters; retired ones with <c>active</c> false, for the quotes that have them.</summary>
    [HttpGet("incentive-schemes")]
    public async Task<ActionResult<List<IncentiveSchemeDto>>> GetIncentiveSchemes(CancellationToken cancellationToken) =>
        Ok(await lookups.GetIncentiveSchemesAsync(cancellationToken));

    /// <summary>Product price lists (markup, VAT, fees).</summary>
    [HttpGet("product-price-lists")]
    public async Task<ActionResult<List<ProductPriceListDto>>> GetProductPriceLists(CancellationToken cancellationToken) =>
        Ok(await lookups.GetProductPriceListsAsync(cancellationToken));

    /// <summary>VAT schemes with the blend shape and multipliers the pricing engine applies; retired ones too (<c>active</c> false), for the quotes that use them.</summary>
    [HttpGet("vat-options")]
    public async Task<ActionResult<List<VatOptionDto>>> GetVatOptions(CancellationToken cancellationToken) =>
        Ok(await lookups.GetVatOptionsAsync(cancellationToken));

    /// <summary>The repair states in their order, with workflow flags; retired ones too (<c>active</c> false).</summary>
    [HttpGet("repair-statuses")]
    public async Task<ActionResult<List<RepairStatusDto>>> GetRepairStatuses(CancellationToken cancellationToken) =>
        Ok(await lookups.GetRepairStatusesAsync(cancellationToken));

    /// <summary>Quote lifecycle milestones; retired ones too (<c>active</c> false).</summary>
    [HttpGet("quote-statuses")]
    public async Task<ActionResult<List<LookupItemDto>>> GetQuoteStatuses(CancellationToken cancellationToken) =>
        Ok(await lookups.GetQuoteStatusesAsync(cancellationToken));

    /// <summary>Ducted-system product lines (Standard / Airzone); retired ones too (<c>active</c> false).</summary>
    [HttpGet("duct-system-types")]
    public async Task<ActionResult<List<LookupItemDto>>> GetDuctSystemTypes(CancellationToken cancellationToken) =>
        Ok(await lookups.GetDuctSystemTypesAsync(cancellationToken));

    /// <summary>Quote origin desks (Store / Field); retired ones too (<c>active</c> false).</summary>
    [HttpGet("quote-departments")]
    public async Task<ActionResult<List<LookupItemDto>>> GetQuoteDepartments(CancellationToken cancellationToken) =>
        Ok(await lookups.GetQuoteDepartmentsAsync(cancellationToken));

    /// <summary>Installation time bands (Morning / Afternoon / FullDay); retired ones too (<c>active</c> false).</summary>
    [HttpGet("day-slots")]
    public async Task<ActionResult<List<LookupItemDto>>> GetDaySlots(CancellationToken cancellationToken) =>
        Ok(await lookups.GetDaySlotsAsync(cancellationToken));

    /// <summary>Refrigerants with their global warming potential and safety class; retired ones too (<c>active</c> false).</summary>
    [HttpGet("refrigerants")]
    public async Task<ActionResult<List<RefrigerantDto>>> GetRefrigerants(CancellationToken cancellationToken) =>
        Ok(await lookups.GetRefrigerantsAsync(cancellationToken));

    /// <summary>Kinds of F-Gas record and which way the gas goes in each; retired ones too (<c>active</c> false).</summary>
    [HttpGet("fgas-record-types")]
    public async Task<ActionResult<List<FGasRecordTypeDto>>> GetFGasRecordTypes(CancellationToken cancellationToken) =>
        Ok(await lookups.GetFGasRecordTypesAsync(cancellationToken));

    /// <summary>
    /// HVAC units with their discount ladders, for the quote form's pickers: active units of
    /// <c>category</c> (<c>Outdoor</c> / <c>Indoor</c>) matching every word of <c>search</c> in brand,
    /// model or EAN, among <c>within</c> if given (repeat the parameter), at most <c>limit</c> (default 50, at most 200); or exactly the units of
    /// <c>ids</c> (repeat the parameter), active or not. Ask for one more than you show to know there are more.
    /// </summary>
    [HttpGet("products")]
    public async Task<ActionResult<List<ProductDto>>> GetProducts([FromQuery] ProductLookupQuery query, CancellationToken cancellationToken) =>
        Ok(await lookups.GetProductsAsync(query, cancellationToken));

    /// <summary>
    /// The indoor units the outdoor unit <paramref name="id"/> takes, how many, and in which sizes together. No indoor
    /// units: it has no matrix, and a quote compares refrigerant and power instead.
    /// </summary>
    [HttpGet("products/{id:int}/matrix")]
    public async Task<ActionResult<UnitMatrixDto>> GetUnitMatrix(int id, CancellationToken cancellationToken) =>
        Ok(await matrices.GetAsync(id, cancellationToken));
}
