using HvacErp.Application.Pdf;
using HvacErp.Application.Scheduling;

namespace HvacErp.Application.Common;

/// <summary>
/// Everything a QuestPDF generator needs beyond the entity itself: the admin-authored layout, plus
/// the branding bits (portal title, logo image bytes) that Phase 9 parked for the PDF headers. Built
/// by the <c>*PdfService</c> classes from the active <c>PdfTemplate</c> and the <c>PortalBranding</c>
/// row.
/// </summary>
/// <param name="Definition">The layout to render against (never null — falls back to <see cref="PdfTemplateDefaults"/>).</param>
/// <param name="PortalTitle">Brand title text for the header when the template shows it.</param>
/// <param name="LogoImage">PNG/JPEG bytes of the brand logo, or null when none is set / the download failed.</param>
/// <param name="SlotLabels">The names of the time bands (the <c>day_slots</c> lookup) by code, for the work orders.</param>
public sealed record PdfRenderContext(
    PdfTemplateDefinition Definition, string PortalTitle, byte[]? LogoImage, IReadOnlyDictionary<string, string>? SlotLabels = null)
{
    /// <summary>
    /// When an appointment is, as printed: <c>21/07/2026 — MORNING</c>, or from where it starts to where it ends
    /// (<c>21/07/2026 FULL DAY – 23/07/2026 MORNING</c>).
    /// </summary>
    public string Print(PlannedTime when)
    {
        if (when.HalfDays is null)
        {
            return when.Slot is null ? $"{when.Date:dd/MM/yyyy}" : $"{when.Date:dd/MM/yyyy} — {Label(when.Slot)}";
        }

        var (lastDay, lastSlot) = when.Days().Last();
        return $"{when.Date:dd/MM/yyyy} {Label(when.Slot!)} – {lastDay:dd/MM/yyyy} {Label(lastSlot!)}";
    }

    private string Label(string slot) => (SlotLabels?.GetValueOrDefault(slot) ?? slot).ToUpperInvariant();
}
