using HvacErp.Application.Common;

namespace HvacErp.Application.Dtos;

/// <summary>
/// A page of one of the company's reference lists (installers, operators, client sources) for its
/// Admin: retired entries included unless <see cref="Active"/> says otherwise.
/// </summary>
public class ReferenceListQuery : PageRequest
{
    /// <summary>True: only entries in use; false: only retired ones; absent: both.</summary>
    public bool? Active { get; set; }
}

/// <summary>Which installers the Admin's list shows, beside the paging, sort and search every list has.</summary>
public class InstallerListQuery : ReferenceListQuery
{
    /// <summary>Only installers who work for this store: its own and those of every store.</summary>
    public int? StoreId { get; set; }
}

/// <summary>Adds or edits an installer.</summary>
/// <param name="Name">Shown on the calendar, work orders and repairs; unique in the company.</param>
/// <param name="Mobile">Optional.</param>
/// <param name="Email">Optional; a valid address when given.</param>
/// <param name="Department">Optional free text (e.g. the team they belong to).</param>
/// <param name="Crew">The crew they work in, 1–99; installers of a crew are booked together on the calendar.</param>
/// <param name="Active">False retires them: they stay on the records that name them and are no longer offered.</param>
/// <param name="FGasCertificateNumber">Their personal F-Gas certificate, copied on each F-Gas record they sign; optional.</param>
/// <param name="FGasCertificateExpiresOn">The last day it is valid; needs the number.</param>
/// <param name="StoreId">The only store they work for; absent: every store of the company.</param>
public record UpsertInstallerRequest(
    string Name, string? Mobile, string? Email, string? Department, int? Crew, bool Active = true,
    string? FGasCertificateNumber = null, DateTime? FGasCertificateExpiresOn = null, int? StoreId = null);

/// <summary>Assigns an installer to a crew, or clears the assignment when Crew is null.</summary>
public record SetInstallerCrewRequest([property: System.Text.Json.Serialization.JsonRequired] int? Crew);

/// <summary>Adds or edits a sales operator.</summary>
/// <param name="Code">Short code, unique in the company.</param>
/// <param name="Name">Full name.</param>
/// <param name="Extension">Optional phone extension.</param>
/// <param name="Email">Optional; a valid address when given.</param>
/// <param name="Active">False retires them: they stay on the quotes that name them and are no longer offered.</param>
public record UpsertOperatorRequest(string Code, string Name, int? Extension, string? Email, bool Active = true);

/// <summary>Adds or edits a client source (how a client found the company).</summary>
/// <param name="Description">The source's name, unique in the company.</param>
/// <param name="Active">False retires it: it stays on the clients that name it and is no longer offered.</param>
public record UpsertClientSourceRequest(string Description, bool Active = true);
