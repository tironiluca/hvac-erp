namespace HvacErp.Domain.Entities;

/// <summary>
/// F-Gas (EU refrigerant-handling regulation) compliance record. The legacy app had a menu
/// entry for this but no implementation behind it — this is designed fresh, not migrated.
/// Append-only: a wrong record is never changed or deleted, it gets a <see cref="Void"/>.
/// </summary>
public class FGasRecord : IStoreOwned
{
    public int TenantId { get; set; }
    public int StoreId { get; set; }

    public int Id { get; set; }

    public int? QuoteId { get; set; }
    public Quote? Quote { get; set; }

    public int? RepairId { get; set; }
    public Repair? Repair { get; set; }

    /// <summary>The gas as recorded: a <see cref="Refrigerant"/> code, or free text on records older than that lookup.</summary>
    public string GasType { get; set; } = string.Empty;

    /// <summary>The <see cref="Refrigerant"/> it is; null on an old record whose text names none.</summary>
    public string? RefrigerantCode { get; set; }

    /// <summary>The <see cref="FGasRecordType"/> code. Null only on a record of the release before the lookup.</summary>
    public string? Type { get; set; }

    public decimal KilogramsOfGas { get; set; }

    /// <summary>Tonnes of CO₂ equivalent: kilograms × GWP / 1000 on the day of the record. Null when the gas is unknown.</summary>
    public decimal? Co2EquivalentTonnes { get; set; }

    /// <summary>What a leak check found; null for every other type.</summary>
    public bool? LeakFound { get; set; }

    public int? TechnicianId { get; set; }

    /// <summary>The certified installer who did the work.</summary>
    public Installer? Technician { get; set; }

    /// <summary>The technician's certificate on the day of the record: a renewal does not rewrite history.</summary>
    public string? TechnicianCertificate { get; set; }

    /// <summary>The company's certificate on the day of the record.</summary>
    public string? CompanyCertificate { get; set; }

    /// <summary>Whether <see cref="Type"/> is a top-up. Written for the release before the types, until the column goes.</summary>
    public bool IsRefill { get; set; }
    public bool HasExtraCharge { get; set; }
    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;

    /// <summary>The entry that voids this record, when it was made in error.</summary>
    public FGasRecordVoid? Void { get; set; }
}

/// <summary>
/// The correcting entry of an F-Gas record made in error: who voided it, when and why. The record stays
/// in the register, marked, and no longer counts towards the kilograms. Append-only, at most one per record.
/// </summary>
public class FGasRecordVoid : ITenantOwned
{
    public int TenantId { get; set; }

    public int Id { get; set; }

    public int FGasRecordId { get; set; }
    public FGasRecord FGasRecord { get; set; } = null!;

    public string Reason { get; set; } = string.Empty;
    public DateTime VoidedAt { get; set; } = DateTime.UtcNow;

    /// <summary>The name of who voided it.</summary>
    public string? VoidedBy { get; set; }
}
