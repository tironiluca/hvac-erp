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

    public string GasType { get; set; } = string.Empty;
    public decimal KilogramsOfGas { get; set; }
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
