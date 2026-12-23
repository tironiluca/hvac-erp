namespace HvacErp.Application.Dtos;

/// <summary>The indoor units an outdoor one takes. No indoor units: the outdoor unit has no matrix.</summary>
/// <param name="MaxIndoorUnits">How many it takes at once; null when the source does not say.</param>
/// <param name="Source">Where this comes from: document, edition, page.</param>
/// <param name="IndoorUnits">The units it takes, by brand and model, retired ones included.</param>
/// <param name="Combinations">The sizes it takes together, smallest first; empty when any are, within the number of units and their power.</param>
public record UnitMatrixDto(int? MaxIndoorUnits, string? Source, List<MatrixIndoorUnitDto> IndoorUnits, List<MatrixCombinationDto> Combinations);

/// <summary>An indoor unit of a matrix.</summary>
/// <param name="Size">Its size as the combinations write it, such as <c>25</c>.</param>
public record MatrixIndoorUnitDto(int ProductId, string Brand, string Model, bool Active, string? Size);

/// <summary>Sizes of indoor units allowed together, and what the outdoor unit then delivers.</summary>
/// <param name="Sizes">The sizes joined by <c>+</c>, such as <c>25+25+35</c>.</param>
/// <param name="CoolingKw">Cooling capacity in kW, if known.</param>
/// <param name="HeatingKw">Heating capacity in kW, if known.</param>
public record MatrixCombinationDto(string Sizes, decimal? CoolingKw, decimal? HeatingKw);

/// <summary>An indoor unit to put in a matrix; its size is needed when the matrix has combinations.</summary>
public record MatrixIndoorUnitInput(int ProductId, string? Size);

/// <summary>What an outdoor unit takes, replacing what was entered before.</summary>
public record UpdateUnitMatrixRequest(int? MaxIndoorUnits, string? Source, List<MatrixIndoorUnitInput> IndoorUnits, List<MatrixCombinationDto> Combinations);

/// <summary>An outdoor unit with a matrix, for the list.</summary>
/// <param name="IndoorUnits">How many indoor units its matrix lists.</param>
/// <param name="Combinations">How many combinations of sizes it allows; 0 when any.</param>
public record UnitMatrixListItemDto(
    int ProductId, string Brand, string Model, bool Active, int? MaxIndoorUnits, int IndoorUnits, int Combinations,
    string? Source, DateTime UpdatedAt, string? UpdatedBy);
