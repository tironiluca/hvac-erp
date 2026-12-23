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

/// <summary>What a file of matrices would change, or has changed.</summary>
/// <param name="Applied">Whether it was saved: never for a dry run, nor when a row has a problem.</param>
/// <param name="OutdoorUnits">Each outdoor unit the file names, in its order.</param>
/// <param name="Problems">What is wrong with it, by line; the first 100.</param>
/// <param name="ProblemCount">How many problems there are in all.</param>
/// <param name="IgnoredColumns">Headers it does not know.</param>
public record UnitMatrixImportDto(
    bool Applied, List<UnitMatrixImportItemDto> OutdoorUnits, List<ImportProblemDto> Problems, int ProblemCount, List<string> IgnoredColumns);

/// <summary>What a file changes about one outdoor unit; all zero when it says what is there already.</summary>
/// <param name="IsNew">It had no matrix before.</param>
/// <param name="IndoorUnits">The indoor units it takes; changed: another size.</param>
/// <param name="Combinations">The combinations; changed: another capacity.</param>
/// <param name="DetailsChanged">Whether the number of units it takes or the source changes.</param>
public record UnitMatrixImportItemDto(
    int ProductId, string Brand, string Model, bool IsNew, ImportCountsDto IndoorUnits, ImportCountsDto Combinations, bool DetailsChanged);

/// <summary>How many entries an import adds, changes and removes.</summary>
public record ImportCountsDto(int Added, int Changed, int Removed);

/// <summary>Something wrong with a file to import.</summary>
/// <param name="Line">The line of the file, the header being 1.</param>
public record ImportProblemDto(int Line, string Message);

/// <summary>An outdoor unit with a matrix, for the list.</summary>
/// <param name="IndoorUnits">How many indoor units its matrix lists.</param>
/// <param name="Combinations">How many combinations of sizes it allows; 0 when any.</param>
public record UnitMatrixListItemDto(
    int ProductId, string Brand, string Model, bool Active, int? MaxIndoorUnits, int IndoorUnits, int Combinations,
    string? Source, DateTime UpdatedAt, string? UpdatedBy);
