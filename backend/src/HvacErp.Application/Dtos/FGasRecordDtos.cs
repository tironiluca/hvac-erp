using HvacErp.Application.Common;

namespace HvacErp.Application.Dtos;

/// <summary>Why an F-Gas record does not count: it was made in error.</summary>
/// <param name="VoidedAt">When it was voided (UTC).</param>
/// <param name="VoidedBy">Who voided it.</param>
/// <param name="Reason">What was wrong with it.</param>
public record FGasVoidDto(DateTime VoidedAt, string? VoidedBy, string Reason);

/// <summary>Voids an F-Gas record made in error.</summary>
/// <param name="Reason">What was wrong with it (required, 500 characters at most).</param>
public record VoidFGasRecordRequest(string Reason);

/// <summary>An F-Gas refrigerant-handling record.</summary>
/// <param name="Void">The entry that voids it; null while it counts.</param>
public record FGasRecordDto(
    int Id,
    int? QuoteId,
    int? RepairId,
    string GasType,
    decimal KilogramsOfGas,
    bool IsRefill,
    bool HasExtraCharge,
    DateTime RecordedAt,
    FGasVoidDto? Void);

/// <summary>Create payload for an F-Gas record (exactly one of quote / repair).</summary>
public record UpsertFGasRecordRequest(
    int? QuoteId,
    int? RepairId,
    string GasType,
    decimal KilogramsOfGas,
    bool IsRefill,
    bool HasExtraCharge);

/// <summary>
/// A page of the F-Gas register. <see cref="PageRequest.Search"/> matches the client's name or code, the
/// gas, or the quote or repair number when the term is a number; sortable by <c>recordedAt</c> (default,
/// newest first), <c>client</c>, <c>gas</c>, <c>kilograms</c> and <c>store</c>.
/// </summary>
public class FGasRegisterQuery : PageRequest
{
    /// <summary>Only records made at or after this moment.</summary>
    public DateTime? From { get; set; }

    /// <summary>Only records made before this moment.</summary>
    public DateTime? To { get; set; }

    /// <summary>Only this gas, whatever its case. The totals ignore it: they are per gas already.</summary>
    public string? GasType { get; set; }

    /// <summary>Only refills (true) or only first charges (false).</summary>
    public bool? IsRefill { get; set; }

    /// <summary>Only voided records (true) or only those that count (false). The totals never count a voided one.</summary>
    public bool? Voided { get; set; }

    /// <summary>
    /// Only this store's records. It narrows what the caller already sees and never widens it: a store
    /// outside the caller's stores matches nothing.
    /// </summary>
    public int? StoreId { get; set; }
}

/// <summary>An F-Gas record as a row of the register: whose it is and which quote or repair it documents.</summary>
/// <param name="Id">The record's id.</param>
/// <param name="StoreId">The store of its quote or repair.</param>
/// <param name="StoreName">That store's name.</param>
/// <param name="RecordedAt">When it was recorded (UTC).</param>
/// <param name="ClientId">The client of its quote or repair.</param>
/// <param name="ClientName">That client's name.</param>
/// <param name="QuoteId">The quote it documents, or null.</param>
/// <param name="RepairId">The repair it documents, or null.</param>
/// <param name="Reference">The quote's number (<c>12/1</c>) or the repair's (<c>#34</c>).</param>
/// <param name="GasType">The gas, as typed.</param>
/// <param name="KilogramsOfGas">Kilograms handled.</param>
/// <param name="IsRefill">Whether gas was added to a system in use, not charged into a new one.</param>
/// <param name="HasExtraCharge">Whether an additional charge was needed.</param>
/// <param name="Void">The entry that voids it; null while it counts.</param>
public record FGasRegisterItemDto(
    int Id,
    int StoreId,
    string StoreName,
    DateTime RecordedAt,
    int ClientId,
    string ClientName,
    int? QuoteId,
    int? RepairId,
    string Reference,
    string GasType,
    decimal KilogramsOfGas,
    bool IsRefill,
    bool HasExtraCharge,
    FGasVoidDto? Void);

/// <summary>What the register's records of one gas add up to, without the voided ones.</summary>
/// <param name="GasType">The gas, in capitals.</param>
/// <param name="Records">How many records.</param>
/// <param name="Kilograms">Kilograms in all.</param>
/// <param name="RefillKilograms">The part of them that was refills.</param>
public record FGasTotalDto(string GasType, int Records, decimal Kilograms, decimal RefillKilograms);
