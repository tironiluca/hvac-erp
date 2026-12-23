using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Interfaces;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;

namespace HvacErp.Application.Common;

/// <summary>
/// Assembles the <see cref="PdfRenderContext"/> the QuestPDF generators need: the active template's
/// definition for the document type plus the title and logo image bytes of the company's own look
/// (<c>TenantBranding</c>), else the deployment's (<c>PortalBranding</c>) — best-effort: a
/// missing/unreachable logo just yields null, never an error.
/// </summary>
public static class PdfRenderContextFactory
{
    private const string DefaultTitle = PortalBranding.DefaultPortalTitle;

    /// <summary>Builds the render context for <paramref name="documentType"/> from the active template and the company's (else the deployment's) branding.</summary>
    public static async Task<PdfRenderContext> CreateAsync(
        PdfDocumentType documentType,
        IAppDbContext context,
        IPdfTemplateService templates,
        IFileStorageService storage,
        CancellationToken cancellationToken)
    {
        var definition = await templates.GetActiveDefinitionAsync(documentType, cancellationToken);

        // Documents carry the look of the company that issues them. Picked by the request's tenant,
        // so a document never gets another company's logo, whatever context it is made in.
        var tenantId = context.Tenant.TenantId;
        var branding = tenantId is null
            ? null
            : await context.TenantBrandings.AsNoTracking()
                .Where(b => b.TenantId == tenantId)
                .Select(b => new { b.PortalTitle, b.LogoUrl })
                .FirstOrDefaultAsync(cancellationToken);
        branding ??= await context.PortalBrandings.AsNoTracking()
            .Select(b => new { b.PortalTitle, b.LogoUrl })
            .FirstOrDefaultAsync(cancellationToken);

        var title = string.IsNullOrWhiteSpace(branding?.PortalTitle) ? DefaultTitle : branding!.PortalTitle;

        byte[]? logo = null;
        if (definition.Header.ShowLogo && !string.IsNullOrWhiteSpace(branding?.LogoUrl))
        {
            logo = await storage.TryDownloadAsync(branding!.LogoUrl!, cancellationToken);
        }

        var slots = documentType == PdfDocumentType.Quote
            ? null
            : await context.DaySlots.AsNoTracking().ToDictionaryAsync(s => s.Code, s => s.Label, cancellationToken);
        return new PdfRenderContext(definition, title, logo, slots);
    }
}
