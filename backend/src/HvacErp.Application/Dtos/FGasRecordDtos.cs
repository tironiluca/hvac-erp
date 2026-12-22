using HvacErp.Application.Common;

namespace HvacErp.Application.Dtos;

/// <summary>An F-Gas refrigerant-handling record.</summary>
public record FGasRecordDto(
    int Id,
    int? QuoteId,
    int? RepairId,
    string GasType,
    decimal KilogramsOfGas,
    bool IsRefill,
    bool HasExtraCharge,
    DateTime RecordedAt);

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
    bool HasExtraCharge);

/// <summary>What the register's records of one gas add up to.</summary>
/// <param name="GasType">The gas, in capitals.</param>
/// <param name="Records">How many records.</param>
/// <param name="Kilograms">Kilograms in all.</param>
/// <param name="RefillKilograms">The part of them that was refills.</param>
public record FGasTotalDto(string GasType, int Records, decimal Kilograms, decimal RefillKilograms);
