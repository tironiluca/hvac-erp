using HvacErp.Domain.Entities;

namespace HvacErp.Application.Common;

/// <summary>
/// Renders a field work-order PDF for a scheduled installation. The caller must pass a
/// <see cref="ScheduledInstallation"/> with Quote (+Client), and Installers (+Installer)
/// eager-loaded, and a <see cref="PdfRenderContext"/> holding the active template + branding.
/// </summary>
public interface IInstallationDocumentGenerator
{
    /// <summary>Renders the installation work-order PDF bytes.</summary>
    byte[] Generate(ScheduledInstallation installation, PdfRenderContext context);
}
