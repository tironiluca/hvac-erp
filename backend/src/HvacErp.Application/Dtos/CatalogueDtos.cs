namespace HvacErp.Application.Dtos;

/// <summary>A product type for its Admin, with how many service items it classifies.</summary>
public record ProductTypeAdminDto(int Id, string Name, string? Description, int ServiceItems);

/// <summary>Adds or edits a product type.</summary>
/// <param name="Name">Unique in the company.</param>
/// <param name="Description">Optional.</param>
public record UpsertProductTypeRequest(string Name, string? Description);

/// <summary>Adds or edits a service item (labour or consumable line).</summary>
/// <param name="Name">Shown on quotes, repairs and PDFs; unique in the company.</param>
/// <param name="Description">Optional.</param>
/// <param name="Price">Unit price, not negative. A new price applies to lines added from now on.</param>
/// <param name="ProductTypeId">Optional classification.</param>
/// <param name="Active">
/// False retires it: it stays on the records that name it and is no longer offered. A row the pricing
/// engine reads (with a code) stays active.
/// </param>
public record UpsertServiceItemRequest(string Name, string? Description, decimal Price, int? ProductTypeId, bool Active = true);

/// <summary>Adds or edits an extra-work type.</summary>
/// <param name="Code">Stable key, unique in the company: letters, digits and underscores, set when the type is added and fixed after.</param>
/// <param name="Label">Shown on the quote form and the PDF.</param>
/// <param name="Description">Optional.</param>
/// <param name="DefaultPrice">Unit price, not negative.</param>
/// <param name="QuantityBased">True when the line takes a quantity (metres, holes); false for an on/off extra.</param>
/// <param name="ExcludedFromVat">True for an extra billed flat, outside the VAT-blended total.</param>
/// <param name="SortOrder">Position on the quote form.</param>
/// <param name="Active">False retires it: it stays on the quotes that name it and is no longer offered.</param>
/// <param name="InstallationHours">A crew's hours for one of it, for the estimated length of an installation; 0 when it adds none.</param>
public record UpsertExtraTypeRequest(
    string Code,
    string Label,
    string? Description,
    decimal DefaultPrice,
    bool QuantityBased,
    bool ExcludedFromVat,
    int SortOrder,
    bool Active = true,
    decimal InstallationHours = 0);

/// <summary>
/// An incentive scheme for its Admin: its calculation (<see cref="Domain.Entities.IncentiveScheme"/>),
/// what the quote PDF prints for it, and how many quotes carry it.
/// </summary>
/// <param name="PdfLabel">Printed in the quote PDF's pricing summary; the block title of an invoice discount.</param>
/// <param name="PdfInvoiceDiscountNote">Printed inside the invoice-discount block of a quote that has both.</param>
public record IncentiveSchemeAdminDto(
    int Id,
    string Code,
    string Label,
    string? Description,
    string Kind,
    decimal? DefaultAmount,
    decimal? Percent,
    bool AddToPrice,
    bool ChargeBeforeVat,
    bool IncludeInInvoiceDiscountBasis,
    bool RequiresVat,
    bool RequiresConfirmation,
    decimal? Threshold,
    decimal? RateBelowThreshold,
    decimal? RateAboveThreshold,
    decimal? RoundingStep,
    string? PdfLabel,
    string? PdfInvoiceDiscountNote,
    int SortOrder,
    bool Active,
    int Quotes);

/// <summary>
/// Adds or edits an incentive scheme. The kind decides which parameters count: those of the other kind
/// are ignored and stored empty. Every figure takes at most two decimals.
/// </summary>
/// <param name="Code">Stable key, unique in the company: letters, digits and underscores, set when the scheme is added and fixed after.</param>
/// <param name="Label">Shown on the quote form; unique in the company.</param>
/// <param name="Kind">The calculation, <c>QuoteAmount</c> or <c>InvoiceDiscount</c>; fixed once the scheme is added.</param>
/// <param name="SortOrder">Position on the quote form and the PDF.</param>
/// <param name="Description">Optional.</param>
/// <param name="DefaultAmount"><c>QuoteAmount</c>: the € amount proposed on a quote, not negative. Optional.</param>
/// <param name="Percent">
/// <c>QuoteAmount</c>: the percentage of the equipment list total proposed on a quote (0–100, optional; a
/// newly ticked scheme starts from it when set). <c>InvoiceDiscount</c>: the share of the invoice total the
/// customer pays, above 0 and up to 100; fixed once a quote carries the scheme.
/// </param>
/// <param name="AddToPrice"><c>QuoteAmount</c>: whether the amount is charged, else only shown.</param>
/// <param name="ChargeBeforeVat"><c>QuoteAmount</c>: a charged amount goes on the machines side, before VAT.</param>
/// <param name="IncludeInInvoiceDiscountBasis"><c>QuoteAmount</c>: the amount counts towards the invoice-discount basis.</param>
/// <param name="RequiresVat"><c>InvoiceDiscount</c>: computes to nothing on a VAT-exempt quote.</param>
/// <param name="RequiresConfirmation"><c>InvoiceDiscount</c>: the customer accepts it separately, on the quote.</param>
/// <param name="Threshold"><c>InvoiceDiscount</c>: the basis from which the second rate applies, not negative.</param>
/// <param name="RateBelowThreshold"><c>InvoiceDiscount</c>: the multiplier below the threshold, above 0.</param>
/// <param name="RateAboveThreshold"><c>InvoiceDiscount</c>: the multiplier from the threshold up, above 0.</param>
/// <param name="RoundingStep"><c>InvoiceDiscount</c>: the total is raised to the next multiple of this step, above 0.</param>
/// <param name="PdfLabel">Printed in the PDF's pricing summary; the block title of an invoice discount. Optional.</param>
/// <param name="PdfInvoiceDiscountNote"><c>QuoteAmount</c>: printed inside the invoice-discount block of a quote that has both. Optional.</param>
/// <param name="Active">False retires it: it stays on the quotes that carry it and is no longer offered.</param>
public record UpsertIncentiveSchemeRequest(
    string Code,
    string Label,
    string Kind,
    int SortOrder,
    string? Description = null,
    decimal? DefaultAmount = null,
    decimal? Percent = null,
    bool AddToPrice = false,
    bool ChargeBeforeVat = false,
    bool IncludeInInvoiceDiscountBasis = false,
    bool RequiresVat = false,
    bool RequiresConfirmation = false,
    decimal? Threshold = null,
    decimal? RateBelowThreshold = null,
    decimal? RateAboveThreshold = null,
    decimal? RoundingStep = null,
    string? PdfLabel = null,
    string? PdfInvoiceDiscountNote = null,
    bool Active = true);

/// <summary>
/// A price list for its Admin: its percentages and fees, the cascading discount ladder in order,
/// and how many products use it.
/// </summary>
public record PriceListAdminDto(
    int Id,
    string Description,
    decimal Vat,
    decimal Markup,
    decimal InitialDiscount,
    decimal TransportFee,
    decimal WasteDisposalFee,
    decimal DepositFee,
    bool CoversExternalCode,
    IReadOnlyList<decimal> DiscountTiers,
    int Products);

/// <summary>Adds or edits a price list.</summary>
/// <param name="Description">Unique in the company.</param>
/// <param name="Vat">Percentage, 0–100.</param>
/// <param name="Markup">Percentage, not negative.</param>
/// <param name="InitialDiscount">Percentage, 0–100.</param>
/// <param name="TransportFee">Amount, not negative.</param>
/// <param name="WasteDisposalFee">Amount, not negative.</param>
/// <param name="DepositFee">Amount, not negative.</param>
/// <param name="CoversExternalCode">Whether the list covers units with an external (supplier) code.</param>
/// <param name="DiscountTiers">
/// The cascading discount ladder, applied in this order, each a percentage from 0 to 100; at most
/// <c>CatalogueService.MaxDiscountTiers</c>. It replaces the list's ladder; it applies to quotes
/// priced from now on.
/// </param>
public record UpsertPriceListRequest(
    string Description,
    decimal Vat,
    decimal Markup,
    decimal InitialDiscount,
    decimal TransportFee,
    decimal WasteDisposalFee,
    decimal DepositFee,
    bool CoversExternalCode,
    IReadOnlyList<decimal>? DiscountTiers);

/// <summary>Which products the Admin's list shows, beside the paging, sort and search every list has.</summary>
public class ProductListQuery : ReferenceListQuery
{
    /// <summary>Only products of this category: <c>Outdoor</c> or <c>Indoor</c>.</summary>
    public string? Category { get; set; }

    /// <summary>Only products sold on this price list.</summary>
    public int? PriceListId { get; set; }
}

/// <summary>What a product cost from a moment on, until the next change of its prices.</summary>
/// <param name="ValidFrom">When these prices were set (UTC).</param>
/// <param name="ChangedBy">Who set them; null for an import, and for the prices a product had when the history began.</param>
public record ProductPriceDto(
    DateTime ValidFrom,
    decimal Price,
    decimal? PricePrepared,
    decimal? PriceNotPrepared,
    decimal? HydronicPrice,
    decimal ExtraPrice,
    string? ChangedBy);

/// <summary>A product for its Admin: every field of the catalogue entry.</summary>
/// <param name="PriceList">The description of its price list.</param>
/// <param name="Category"><c>Outdoor</c> or <c>Indoor</c>: which of the wizard's lists offers it; null: neither.</param>
/// <param name="HasPhoto">Whether it has a photo; <c>GET /api/admin/products/{id}/photo/url</c> links to it.</param>
public record ProductAdminDto(
    int Id,
    int PriceListId,
    string PriceList,
    string Brand,
    string Model,
    string? Category,
    string? Ean,
    decimal Price,
    decimal? PricePrepared,
    decimal? PriceNotPrepared,
    bool IsHydronic,
    decimal? HydronicPrice,
    decimal ExtraPrice,
    decimal? MaxBtu,
    decimal? Power,
    decimal? MaxLiters,
    string? RefrigerantGas,
    string? CoolingClass,
    string? HeatingClass,
    string? NoiseLevel,
    bool Wifi,
    string? Color,
    string? Dimensions,
    string? Filters,
    string? Accessories,
    string? RefWarranty,
    string? CoverCode,
    int Stock,
    string? StockNotes,
    string? Location,
    bool HasPhoto,
    bool Active);

/// <summary>Adds or edits a product. Amounts and figures take at most two decimals and cannot be negative.</summary>
/// <param name="PriceListId">The price list it is sold on, whose discount ladder applies to it.</param>
/// <param name="Brand">With the model, unique on the price list.</param>
/// <param name="Model">With the brand, unique on the price list.</param>
/// <param name="Category"><c>Outdoor</c> or <c>Indoor</c>: which of the wizard's lists offers it.</param>
/// <param name="Price">The list price, used wherever a more specific one below is not set.</param>
/// <param name="PricePrepared">The list price on a quote whose site has its wiring and piping already.</param>
/// <param name="PriceNotPrepared">The list price on any other quote.</param>
/// <param name="IsHydronic">Hydronic unit: priced at <paramref name="HydronicPrice"/> and exempt from the refrigerant-gas match.</param>
/// <param name="HydronicPrice">The list price of a hydronic unit, whatever the site.</param>
/// <param name="RefrigerantGas">The indoor units of a quote must share the outdoor unit's.</param>
/// <param name="Ean">The bar code, which an ERP order carries as the article's code.</param>
/// <param name="Active">False retires it: it stays on the quotes that name it and is no longer offered.</param>
public record UpsertProductRequest(
    int PriceListId,
    string Brand,
    string Model,
    string Category,
    decimal Price,
    string? Ean = null,
    decimal? PricePrepared = null,
    decimal? PriceNotPrepared = null,
    bool IsHydronic = false,
    decimal? HydronicPrice = null,
    decimal ExtraPrice = 0m,
    decimal? MaxBtu = null,
    decimal? Power = null,
    decimal? MaxLiters = null,
    string? RefrigerantGas = null,
    string? CoolingClass = null,
    string? HeatingClass = null,
    string? NoiseLevel = null,
    bool Wifi = false,
    string? Color = null,
    string? Dimensions = null,
    string? Filters = null,
    string? Accessories = null,
    string? RefWarranty = null,
    string? CoverCode = null,
    int Stock = 0,
    string? StockNotes = null,
    string? Location = null,
    bool Active = true);
