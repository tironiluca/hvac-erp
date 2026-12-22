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

/// <summary>Who signed an F-Gas record, with the certificates that were valid on its day.</summary>
/// <param name="TechnicianId">The installer who did the work.</param>
/// <param name="TechnicianName">Their name.</param>
/// <param name="TechnicianCertificate">Their certificate on that day; null when they had no valid one.</param>
/// <param name="CompanyCertificate">The company's on that day; null when it had no valid one.</param>
public record FGasSignatureDto(int? TechnicianId, string? TechnicianName, string? TechnicianCertificate, string? CompanyCertificate);

/// <summary>An F-Gas refrigerant-handling record.</summary>
/// <param name="GasType">The refrigerant's code; the text as typed on records older than the refrigerants' list.</param>
/// <param name="Type">What was done, a code of <c>/api/lookups/fgas-record-types</c>.</param>
/// <param name="KilogramsOfGas">Kilograms put in or taken out; zero when none moved.</param>
/// <param name="Co2EquivalentTonnes">Their tonnes of CO₂ equivalent on the day of the record; null when the gas is unknown.</param>
/// <param name="LeakFound">What a leak check found; null for the other types.</param>
/// <param name="Signature">Who did it and under which certificates.</param>
/// <param name="Void">The entry that voids it; null while it counts.</param>
public record FGasRecordDto(
    int Id,
    int? QuoteId,
    int? RepairId,
    string GasType,
    string Type,
    decimal KilogramsOfGas,
    decimal? Co2EquivalentTonnes,
    bool? LeakFound,
    bool HasExtraCharge,
    DateTime RecordedAt,
    FGasSignatureDto Signature,
    FGasVoidDto? Void);

/// <summary>Create payload for an F-Gas record (exactly one of quote / repair).</summary>
/// <param name="GasType">An offered refrigerant; spaces, dashes and case do not matter (<c>r-410a</c>).</param>
/// <param name="Type">What was done, a code of <c>/api/lookups/fgas-record-types</c>.</param>
/// <param name="KilogramsOfGas">Above zero when gas goes in, zero or more when it comes out, zero when none moves.</param>
/// <param name="TechnicianId">The installer who did it; their valid certificate is copied on the record.</param>
/// <param name="LeakFound">Required for a leak check, absent for the other types.</param>
public record UpsertFGasRecordRequest(
    int? QuoteId,
    int? RepairId,
    string GasType,
    string Type,
    decimal KilogramsOfGas,
    bool HasExtraCharge,
    int? TechnicianId = null,
    bool? LeakFound = null);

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

    /// <summary>Only this type of record, by its code.</summary>
    public string? Type { get; set; }

    /// <summary>Only what this installer did.</summary>
    public int? TechnicianId { get; set; }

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
/// <param name="GasType">The refrigerant's code; the text as typed on records older than the refrigerants' list.</param>
/// <param name="Type">What was done, a code of <c>/api/lookups/fgas-record-types</c>.</param>
/// <param name="KilogramsOfGas">Kilograms put in or taken out; zero when none moved.</param>
/// <param name="Co2EquivalentTonnes">Their tonnes of CO₂ equivalent on the day of the record; null when the gas is unknown.</param>
/// <param name="LeakFound">What a leak check found; null for the other types.</param>
/// <param name="HasExtraCharge">Whether an additional charge was needed.</param>
/// <param name="Signature">Who did it and under which certificates.</param>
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
    string Type,
    decimal KilogramsOfGas,
    decimal? Co2EquivalentTonnes,
    bool? LeakFound,
    bool HasExtraCharge,
    FGasSignatureDto Signature,
    FGasVoidDto? Void);

/// <summary>What the register's records of one gas add up to, without the voided ones.</summary>
/// <param name="GasType">The refrigerant's code, or an unknown gas in capitals.</param>
/// <param name="Records">How many records, of every type.</param>
/// <param name="Kilograms">Kilograms put into circuits.</param>
/// <param name="RefillKilograms">The part of them that was top-ups.</param>
/// <param name="RecoveredKilograms">Kilograms taken out of circuits.</param>
/// <param name="Co2EquivalentTonnes">The tonnes of CO₂ equivalent of the kilograms put in; null when the gas is unknown.</param>
public record FGasTotalDto(
    string GasType, int Records, decimal Kilograms, decimal RefillKilograms, decimal RecoveredKilograms, decimal? Co2EquivalentTonnes);
