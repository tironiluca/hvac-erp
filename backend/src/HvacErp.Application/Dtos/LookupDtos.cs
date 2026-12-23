namespace HvacErp.Application.Dtos;

/// <summary>An installer and their crew; <c>Active</c> false once retired (kept for the records naming them).</summary>
/// <param name="StoreId">The only store whose records may newly name them; null: every store.</param>
/// <param name="StoreName">That store's name.</param>
/// <param name="CalendarFeedCreatedAt">When the private address of their calendar was made; null when they have none.</param>
public record InstallerDto(int Id, string Name, string? Mobile, string? Email, string? Department, int? Crew, bool Active,
    string? FGasCertificateNumber = null, DateTime? FGasCertificateExpiresOn = null, int? StoreId = null, string? StoreName = null,
    DateTime? CalendarFeedCreatedAt = null);

/// <summary>The key of an installer's private calendar, shown once.</summary>
/// <param name="Key">Its address is <c>/api/calendar-feeds/{key}.ics</c>.</param>
public record CalendarFeedKeyDto(string Key, DateTime CreatedAt);

/// <summary>A sales operator / agent; <c>Active</c> false once retired.</summary>
public record OperatorDto(int Id, string Code, string Name, int? Extension, string? Email, bool Active);

/// <summary>A client marketing source; <c>Active</c> false once retired.</summary>
public record ClientSourceDto(int Id, string Description, bool Active);

/// <summary>A product type.</summary>
public record ProductTypeDto(int Id, string Name, string? Description);

/// <summary>
/// A labour / consumables price-list item. <paramref name="Code"/> marks a row the pricing engine
/// reads; <paramref name="Active"/> false, a retired one, kept on the records that name it.
/// </summary>
/// <param name="Code">Stable key of the rows the pricing engine reads (<c>BASE_SYSTEM_n</c>, <c>DUCTED_*</c>); null on ordinary items.</param>
public record ServiceItemDto(int Id, string? Code, string Name, string? Description, decimal Price, int? ProductTypeId, bool Active);

/// <summary>An extra-work line type with its default price and pricing flags; <c>Active</c> false once retired.</summary>
/// <param name="InstallationHours">A crew's hours for one of it, for the estimated length of an installation.</param>
public record ExtraTypeDto(
    int Id,
    string Code,
    string Label,
    string? Description,
    decimal DefaultPrice,
    bool QuantityBased,
    bool ExcludedFromVat,
    int SortOrder,
    bool Active,
    decimal InstallationHours);

/// <summary>
/// An incentive scheme with its calculation (<see cref="Domain.Entities.IncentiveScheme"/>). The quote
/// wizard offers them on the quote, and its live price preview mirrors the server calculation from
/// these parameters. A retired one (<paramref name="Active"/> false) is listed so a quote that carries it
/// can keep it; the wizard offers it only to those quotes.
/// </summary>
/// <param name="Percent"><c>QuoteAmount</c>: the % of the equipment list total proposed for a newly ticked scheme. <c>InvoiceDiscount</c>: the share the customer pays.</param>
/// <param name="ChargeBeforeVat">A charged quote amount goes on the machines side, before VAT (else after VAT).</param>
/// <param name="Active">False once retired: offered only to the quotes that already carry it.</param>
public record IncentiveSchemeDto(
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
    int SortOrder,
    bool Active);

/// <summary>
/// A row from one of the Phase 8c enum-replacement lookup tables. A retired row (<paramref name="Active"/> false) is
/// listed so records that already use it can show it; pickers offer it only to those records.
/// </summary>
/// <param name="Active">False once a platform administrator retires the row: offered only to records that have it.</param>
public record LookupItemDto(string Code, string Label, string? Description, string? Color, int SortOrder, bool Active = true);

/// <summary>A VAT scheme with the blend shape and multipliers the pricing engine applies.</summary>
public record VatOptionDto(
    string Code,
    string Label,
    string? Color,
    int SortOrder,
    string BlendShape,
    decimal MachinesMultiplier,
    decimal InstallationMultiplier,
    string PdfLabel,
    bool Active = true);

/// <summary>A repair state with its workflow flags.</summary>
public record RepairStatusDto(
    string Code,
    string Label,
    string? Description,
    string? Color,
    int SortOrder,
    int LegacyOrdinal,
    bool IsTerminal,
    bool RequiresDirectAssistance,
    bool Active = true);

/// <summary>A product price list.</summary>
public record ProductPriceListDto(int Id, string Description, decimal Vat, decimal Markup, bool CoversExternalCode);

/// <summary>One rung of a price list's cascading discount ladder (<see cref="Domain.Entities.PriceListDiscountTier"/>).</summary>
public record DiscountTierDto(int TierOrder, decimal Percentage);

/// <summary>
/// Which catalogue units <c>GET /api/lookups/products</c> returns. With <see cref="Ids"/>, exactly those
/// units (active or not, so a saved quote still shows a unit since retired); otherwise active units of
/// <see cref="Category"/> whose brand, model or EAN contain every word of <see cref="Search"/>, at most
/// <see cref="Limit"/> of them (default <see cref="DefaultLimit"/>, at most <see cref="MaxLimit"/>), by brand and model.
/// </summary>
public record ProductLookupQuery
{
    /// <summary>The page when no <see cref="Limit"/> is given.</summary>
    public const int DefaultLimit = 50;

    /// <summary>The most units one call returns, ids included.</summary>
    public const int MaxLimit = 200;

    /// <summary><c>Outdoor</c> / <c>Indoor</c> (<see cref="Domain.Entities.ProductCategories"/>); any when empty.</summary>
    public string? Category { get; init; }

    /// <summary>Words that must each appear in the brand, the model or the EAN (case-insensitive).</summary>
    public string? Search { get; init; }

    /// <summary>Exact units to load, whatever their category or state.</summary>
    public IReadOnlyList<int>? Ids { get; init; }

    /// <summary>Search among these units only, such as those an outdoor unit's matrix lists; at most <see cref="MaxLimit"/>.</summary>
    public IReadOnlyList<int>? Within { get; init; }

    /// <summary>How many units at most; clamped to 1–<see cref="MaxLimit"/>.</summary>
    public int? Limit { get; init; }
}

/// <summary>An HVAC unit with its price variants and discount ladder.</summary>
/// <param name="IsHydronic">Hydronic unit: priced at <c>HydronicPrice</c>, exempt from the refrigerant-gas match.</param>
public record ProductDto(
    int Id,
    int PriceListId,
    string Brand,
    string Model,
    string? Category,
    string? Ean,
    decimal? MaxBtu,
    decimal? Power,
    decimal Price,
    decimal? HydronicPrice,
    bool IsHydronic,
    decimal? PriceNotPrepared,
    decimal? PricePrepared,
    string? RefrigerantGas,
    bool Wifi,
    bool Active,
    int Stock,
    IReadOnlyList<DiscountTierDto> DiscountTiers);

/// <summary>
/// One row of a structural lookup as the platform administrator's editor sees it, retired rows included.
/// </summary>
/// <param name="Code">The fixed key records store and the SPA translates by.</param>
/// <param name="Label">The default (English) wording; the SPA shows its own translation of the code where it has one.</param>
/// <param name="Description">Optional note on what the entry means.</param>
/// <param name="Color">Optional chip colour, <c>#RRGGBB</c>.</param>
/// <param name="SortOrder">Position in lists and pickers, lowest first.</param>
/// <param name="Active">Retired entries stay on the records that have them but are no longer offered.</param>
/// <param name="Required">The application relies on this code (a workflow step, a default, a pricing rule), so it cannot be retired.</param>
public record StructuralLookupDto(
    string Code, string Label, string? Description, string? Color, int SortOrder, bool Active, bool Required, decimal? Gwp = null);

/// <summary>What the editor may change on a structural lookup row; the code never changes.</summary>
/// <param name="Label">Its name.</param>
/// <param name="Description">Optional explanation.</param>
/// <param name="Color"><c>#RRGGBB</c>, or empty for none.</param>
/// <param name="SortOrder">Its place in the list.</param>
/// <param name="Active">False retires it.</param>
/// <param name="Gwp">A refrigerant's global warming potential, for the records made from now on; absent leaves it. Ignored by the other lookups.</param>
public record UpdateStructuralLookupRequest(string Label, string? Description, string? Color, int SortOrder, bool Active, decimal? Gwp = null);

/// <summary>A refrigerant.</summary>
/// <param name="Code">Its designation (<c>R32</c>).</param>
/// <param name="Label">Its name, with what it is made of for a blend.</param>
/// <param name="Gwp">Global warming potential over 100 years.</param>
/// <param name="SafetyClass">ISO 817 class (<c>A1</c>, <c>A2L</c>, <c>A3</c>).</param>
/// <param name="SortOrder">Its place in the list.</param>
/// <param name="Active">False: no longer offered.</param>
public record RefrigerantDto(string Code, string Label, decimal Gwp, string? SafetyClass, int SortOrder, bool Active);

/// <summary>Adds a refrigerant.</summary>
/// <param name="Code">Its designation, letters and digits (<c>R32</c>); fixed afterwards.</param>
/// <param name="Label">Its name.</param>
/// <param name="Gwp">Global warming potential over 100 years.</param>
/// <param name="SafetyClass">Optional ISO 817 class.</param>
public record CreateRefrigerantRequest(string Code, string Label, decimal Gwp, string? SafetyClass);

/// <summary>A kind of F-Gas record.</summary>
/// <param name="Code">Its code (<c>TopUp</c>).</param>
/// <param name="Label">Its name.</param>
/// <param name="Movement"><c>Charge</c> (gas in: kilograms needed), <c>Recovery</c> (gas out) or <c>None</c> (no kilograms).</param>
/// <param name="SortOrder">Its place in the list.</param>
/// <param name="Active">False: no longer offered.</param>
public record FGasRecordTypeDto(string Code, string Label, string Movement, int SortOrder, bool Active);
