using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Interfaces;
using HvacErp.Application.Modules;

namespace HvacErp.Application.Services;

/// <summary>
/// Default <see cref="IClientOverviewService"/>. Quotes and repairs come from the list services, so a
/// row reads as in its list; everything else is reached through the client's quotes and repairs, which
/// is what keeps each part within the caller's stores.
/// </summary>
public class ClientOverviewService(
    IAppDbContext context,
    IClientService clients,
    IQuoteService quotes,
    IRepairService repairs,
    IModuleSwitches? modules = null) : IClientOverviewService
{
    /// <summary>How many records of each kind the page gets; the totals say when there are more.</summary>
    public const int RecordsPerKind = 50;

    /// <inheritdoc />
    public async Task<ClientOverviewDto> GetAsync(int clientId, CancellationToken cancellationToken = default)
    {
        var client = await clients.GetByIdAsync(clientId, cancellationToken);
        var referrer = client.ReferredByClientId is { } referrerId
            ? await context.Clients.Where(c => c.Id == referrerId).Select(c => c.FullName).FirstOrDefaultAsync(cancellationToken)
            : null;

        var quotePage = await quotes.ListAsync(new QuoteListQuery { ClientId = clientId, Size = RecordsPerKind }, cancellationToken);
        var repairPage = await repairs.ListAsync(new RepairListQuery { ClientId = clientId, Size = RecordsPerKind }, cancellationToken);

        return new ClientOverviewDto(
            client,
            referrer,
            await context.ClientFormerCodes.Where(c => c.ClientId == clientId).OrderBy(c => c.Id).Select(c => c.Code).ToListAsync(cancellationToken),
            new ClientRecordsDto<QuoteListItemDto>(quotePage.Items, quotePage.Total),
            await GetAppointmentsAsync(clientId, cancellationToken),
            new ClientRecordsDto<RepairListItemDto>(repairPage.Items, repairPage.Total),
            (modules ?? AllModulesOn.Instance).IsEnabled(AppModules.FGas) ? await GetFGasRecordsAsync(clientId, cancellationToken) : null,
            await GetDocumentsAsync(clientId, cancellationToken));
    }

    private async Task<ClientRecordsDto<ClientAppointmentDto>> GetAppointmentsAsync(int clientId, CancellationToken cancellationToken)
    {
        var installations = await NewestAsync(
            context.Quotes.Where(q => q.ClientId == clientId).SelectMany(q => q.ScheduledInstallations)
                .OrderByDescending(i => i.Date).ThenByDescending(i => i.Id)
                .Select(i => new
                {
                    i.Id, i.Date, i.Slot, i.HalfDays, i.Notes, i.Status, i.StatusReason, i.Quote.Number, i.Quote.Version, i.Quote.Revision,
                    Installers = i.Installers.OrderBy(x => x.Installer.Name).Select(x => x.Installer.Name).ToList(),
                }),
            cancellationToken);
        var visits = await NewestAsync(
            context.Repairs.Where(r => r.ClientId == clientId).SelectMany(r => r.ScheduleEntries)
                .OrderByDescending(v => v.Date).ThenByDescending(v => v.Id)
                .Select(v => new
                {
                    v.RepairId, v.Date, v.Slot, v.HalfDays, v.Notes, v.Status, v.StatusReason,
                    Installers = v.Installers.OrderBy(x => x.Installer.Name).Select(x => x.Installer.Name).ToList(),
                }),
            cancellationToken);

        return Merge(
            a => a.Date,
            (installations.Items.Select(i => new ClientAppointmentDto(
                ClientAppointmentKind.Installation, i.Id, QuoteMappingExtensions.DisplayNumber(i.Number, i.Version, i.Revision),
                i.Date, i.Slot, i.Installers, i.Notes, i.HalfDays, i.Status, i.StatusReason)), installations.Total),
            (visits.Items.Select(v => new ClientAppointmentDto(
                ClientAppointmentKind.RepairVisit, v.RepairId, RepairReference(v.RepairId),
                v.Date, v.Slot, v.Installers, v.Notes, v.HalfDays, v.Status, v.StatusReason)), visits.Total));
    }

    private async Task<ClientRecordsDto<ClientFGasRecordDto>> GetFGasRecordsAsync(int clientId, CancellationToken cancellationToken)
    {
        var onQuotes = await NewestAsync(
            context.Quotes.Where(q => q.ClientId == clientId).SelectMany(q => q.FGasRecords)
                .OrderByDescending(f => f.RecordedAt).ThenByDescending(f => f.Id)
                .Select(f => new { Record = f, f.Void, f.Quote!.Number, f.Quote.Version, f.Quote.Revision }),
            cancellationToken);
        var onRepairs = await NewestAsync(
            context.Repairs.Where(r => r.ClientId == clientId).SelectMany(r => r.FGasRecords)
                .OrderByDescending(f => f.RecordedAt).ThenByDescending(f => f.Id)
                .Select(f => new { Record = f, f.Void }),
            cancellationToken);

        return Merge(
            f => f.RecordedAt,
            (onQuotes.Items.Select(f => ToDto(f.Record, f.Void, QuoteMappingExtensions.DisplayNumber(f.Number, f.Version, f.Revision))), onQuotes.Total),
            (onRepairs.Items.Select(f => ToDto(f.Record, f.Void, RepairReference(f.Record.RepairId!.Value))), onRepairs.Total));

        static ClientFGasRecordDto ToDto(Domain.Entities.FGasRecord f, Domain.Entities.FGasRecordVoid? v, string reference) =>
            new(f.Id, f.QuoteId, f.RepairId, reference, f.RefrigerantCode ?? f.GasType, FGasRecordService.TypeOf(f), f.KilogramsOfGas, f.Co2EquivalentTonnes,
                f.LeakFound, f.HasExtraCharge, f.RecordedAt,
                v is null ? null : new FGasVoidDto(v.VoidedAt, v.VoidedBy, v.Reason));
    }

    // The paths stay here: a document is named by its record, and that record's endpoint issues the link.
    private async Task<ClientRecordsDto<ClientDocumentDto>> GetDocumentsAsync(int clientId, CancellationToken cancellationToken)
    {
        var ofClient = context.Quotes.Where(q => q.ClientId == clientId);
        var quotePdfs = await NewestAsync(
            ofClient.Where(q => q.PdfPath != null)
                .OrderByDescending(q => q.CreatedAt).ThenByDescending(q => q.Id)
                .Select(q => new { q.Id, q.Number, q.Version, q.Revision, q.CreatedAt }),
            cancellationToken);
        var attachments = await NewestAsync(
            ofClient.SelectMany(q => q.Attachments)
                .OrderByDescending(a => a.UploadedAt).ThenByDescending(a => a.Id)
                .Select(a => new { a.Id, a.QuoteId, a.Quote.Number, a.Quote.Version, a.Quote.Revision, a.FileName, a.UploadedAt }),
            cancellationToken);
        var installationPdfs = await NewestAsync(
            ofClient.SelectMany(q => q.ScheduledInstallations).Where(i => i.ReportPdfPath != null)
                .OrderByDescending(i => i.Date).ThenByDescending(i => i.Id)
                .Select(i => new { i.Id, i.Quote.Number, i.Quote.Version, i.Quote.Revision, i.Date }),
            cancellationToken);
        var repairPdfs = await NewestAsync(
            context.Repairs.Where(r => r.ClientId == clientId && r.PdfPath != null)
                .OrderByDescending(r => r.InsertedAt).ThenByDescending(r => r.Id)
                .Select(r => new { r.Id, r.InsertedAt }),
            cancellationToken);

        return Merge(
            d => d.Date,
            (quotePdfs.Items.Select(q => new ClientDocumentDto(
                ClientDocumentKind.QuotePdf, q.Id, null, QuoteMappingExtensions.DisplayNumber(q.Number, q.Version, q.Revision), null, q.CreatedAt)), quotePdfs.Total),
            (attachments.Items.Select(a => new ClientDocumentDto(
                ClientDocumentKind.QuoteAttachment, a.QuoteId, a.Id, QuoteMappingExtensions.DisplayNumber(a.Number, a.Version, a.Revision), a.FileName, a.UploadedAt)), attachments.Total),
            (installationPdfs.Items.Select(i => new ClientDocumentDto(
                ClientDocumentKind.InstallationPdf, i.Id, null, QuoteMappingExtensions.DisplayNumber(i.Number, i.Version, i.Revision), null, i.Date)), installationPdfs.Total),
            (repairPdfs.Items.Select(r => new ClientDocumentDto(
                ClientDocumentKind.RepairPdf, r.Id, null, RepairReference(r.Id), null, r.InsertedAt)), repairPdfs.Total));
    }

    private static string RepairReference(int id) => $"#{id}";

    // Counts only when the page is full: most clients have a handful of records of each kind.
    private static async Task<(List<T> Items, int Total)> NewestAsync<T>(IQueryable<T> ordered, CancellationToken cancellationToken)
    {
        var items = await ordered.Take(RecordsPerKind).ToListAsync(cancellationToken);
        return (items, items.Count < RecordsPerKind ? items.Count : await ordered.CountAsync(cancellationToken));
    }

    // Each part holds its own newest records, so the newest of them together are among those.
    private static ClientRecordsDto<T> Merge<T>(Func<T, DateTime> date, params (IEnumerable<T> Items, int Total)[] parts) =>
        new([.. parts.SelectMany(p => p.Items).OrderByDescending(date).Take(RecordsPerKind)], parts.Sum(p => p.Total));
}
