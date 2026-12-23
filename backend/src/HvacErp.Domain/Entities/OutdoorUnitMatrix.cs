namespace HvacErp.Domain.Entities;

/// <summary>
/// Which indoor units an outdoor one takes, as its manufacturer publishes it. A quote for a unit with a matrix is
/// checked against it; one without is only checked on refrigerant and power.
/// </summary>
public class OutdoorUnitMatrix : ITenantOwned
{
    /// <summary>The most indoor units a matrix lists: as many as the wizard's search takes at once.</summary>
    public const int MaxListed = 200;

    /// <summary>The most combinations of sizes a matrix holds; a five-port unit has under 800.</summary>
    public const int MaxCombinations = 1000;

    public int TenantId { get; set; }

    public int Id { get; set; }

    /// <summary>The outdoor unit; it has one matrix.</summary>
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    /// <summary>How many indoor units it takes at once; null when the source does not say.</summary>
    public int? MaxIndoorUnits { get; set; }

    /// <summary>Where this comes from: document, edition, page.</summary>
    public string? Source { get; set; }

    public DateTime UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }

    public ICollection<MatrixIndoorUnit> IndoorUnits { get; set; } = new List<MatrixIndoorUnit>();

    /// <summary>The combinations of sizes allowed; none when any is, within the number of units and their power.</summary>
    public ICollection<MatrixCombination> Combinations { get; set; } = new List<MatrixCombination>();
}

/// <summary>An indoor unit an outdoor one takes.</summary>
public class MatrixIndoorUnit : ITenantOwned
{
    public int TenantId { get; set; }

    public int Id { get; set; }

    public int MatrixId { get; set; }
    public OutdoorUnitMatrix Matrix { get; set; } = null!;

    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    /// <summary>Its size as the combinations write it (<c>25</c>); null when there are no combinations.</summary>
    public string? Size { get; set; }
}

/// <summary>Sizes of indoor units an outdoor one takes together, and what it then delivers.</summary>
public class MatrixCombination : ITenantOwned
{
    public int TenantId { get; set; }

    public int Id { get; set; }

    public int MatrixId { get; set; }
    public OutdoorUnitMatrix Matrix { get; set; } = null!;

    /// <summary>The sizes joined by <c>+</c>, smallest first (<c>25+25+35</c>), so each combination is written one way.</summary>
    public string Sizes { get; set; } = string.Empty;

    /// <summary>Cooling capacity with these units, in kW.</summary>
    public decimal? CoolingKw { get; set; }

    /// <summary>Heating capacity with these units, in kW.</summary>
    public decimal? HeatingKw { get; set; }
}
