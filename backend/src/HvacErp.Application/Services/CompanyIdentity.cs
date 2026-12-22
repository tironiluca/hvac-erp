using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Domain.Entities;

namespace HvacErp.Application.Services;

/// <summary>
/// The rules for a company's name, legal name and VAT number, shared by the tenant's own Admin
/// (Company settings) and the platform administrator (Companies).
/// </summary>
public static class CompanyIdentity
{
    /// <summary>
    /// Validates and applies the identity to <paramref name="tenant"/> without saving. The name is
    /// required and unique across companies (case-insensitive) because it is what the company switcher
    /// shows; blank optional fields are stored as null.
    /// </summary>
    /// <exception cref="BusinessRuleException">The name is blank or a value is too long.</exception>
    /// <exception cref="ConflictException">Another company already has the name.</exception>
    public static async Task ApplyAsync(
        IAppDbContext context,
        Tenant tenant,
        string? name,
        string? legalName,
        string? vatNumber,
        CancellationToken cancellationToken = default)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            throw new BusinessRuleException("A company needs a name.");
        }

        var legal = Clean(legalName);
        var vat = Clean(vatNumber);
        EnsureLength(trimmed, Tenant.NameMaxLength, "The company name");
        EnsureLength(legal, Tenant.LegalNameMaxLength, "The legal name");
        EnsureLength(vat, Tenant.VatNumberMaxLength, "The VAT number");

        // `tenants` is shared by every company: this lookup deliberately sees all of them.
        if (await context.Tenants.AnyAsync(t => t.Id != tenant.Id && t.Name.ToLower() == trimmed.ToLower(), cancellationToken))
        {
            throw new ConflictException($"A company called '{trimmed}' already exists.");
        }

        tenant.Name = trimmed;
        tenant.LegalName = legal;
        tenant.VatNumber = vat;
    }

    /// <summary>
    /// The company's F-Gas certificate, copied on each F-Gas record made while it holds. Blank clears it.
    /// </summary>
    /// <exception cref="BusinessRuleException">The number is too long, or an expiry comes without a number.</exception>
    public static void ApplyFGasCertificate(Tenant tenant, string? number, DateTime? expiresOn)
    {
        var certificate = Clean(number);
        EnsureLength(certificate, Tenant.FGasCertificateMaxLength, "The F-Gas certificate");
        tenant.FGasCertificateExpiresOn = CertificateExpiry(certificate, expiresOn);
        tenant.FGasCertificateNumber = certificate;
    }

    /// <summary>The expiry of a certificate, which means nothing without the certificate.</summary>
    internal static DateTime? CertificateExpiry(string? number, DateTime? expiresOn) => number is null && expiresOn is not null
        ? throw new BusinessRuleException("An expiry date needs the certificate's number.")
        : expiresOn;

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static void EnsureLength(string? value, int max, string label)
    {
        if (value is not null && value.Length > max)
        {
            throw new BusinessRuleException($"{label} can be at most {max} characters long.");
        }
    }
}
