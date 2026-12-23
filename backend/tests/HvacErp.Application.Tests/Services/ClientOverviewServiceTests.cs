using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Modules;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>
/// The client page: every kind of record that names the client and nothing about anybody else, in one
/// order, within the caller's stores, with totals that hold past the number of rows sent.
/// </summary>
public class ClientOverviewServiceTests
{
    private readonly string _database = $"client-overview-{Guid.NewGuid():N}";
    private readonly AppDbContext _db;

    public ClientOverviewServiceTests()
    {
        _db = TestDb.Create(databaseName: _database);
    }

    private static DateTime On(int day) => new(2026, 6, day, 0, 0, 0, DateTimeKind.Utc);

    private ClientOverviewService Service(AppDbContext? db = null, IModuleSwitches? modules = null)
    {
        db ??= _db;
        var user = new FakeCurrentUser();
        return new ClientOverviewService(
            db,
            new ClientService(db, new FakeCurrentUser()),
            new QuoteService(db, new QuoteNumberingService(db), new QuotePricingService(db), user),
            new RepairService(db, user),
            modules);
    }

    private async Task<(Client Mario, Quote Quote, Repair Repair)> SeedAsync()
    {
        var friend = new Client { Code = "C0", FullName = "Anna Bianchi" };
        var mario = new Client { Code = "C1", FullName = "Mario Rossi", ReferredByClient = friend };
        var luigi = new Client { Code = "C2", FullName = "Luigi Verdi" };
        var fitter = new Installer { Name = "Bruno" };
        var second = new Installer { Name = "Aldo" };

        var quote = new Quote
        {
            Client = mario, Number = 7, Version = 2, Revision = 1, CreatedAt = On(1), CurrentStatus = QuoteStatusCodes.Confirmed, PdfPath = "quotes/7.pdf",
        };
        quote.Attachments.Add(new QuoteAttachment { FileName = "site.jpg", FilePath = "quotes/7/site.jpg", UploadedAt = On(3) });
        quote.FGasRecords.Add(new FGasRecord { GasType = "R32", KilogramsOfGas = 1.2m, RecordedAt = On(10) });
        quote.ScheduledInstallations.Add(new ScheduledInstallation
        {
            Date = On(10), Slot = DaySlotCodes.Morning, Notes = "Third floor", ReportPdfPath = "installations/1.pdf",
            Installers = [new AppointmentInstaller { Installer = fitter }, new AppointmentInstaller { Installer = second }],
        });

        var repair = new Repair { Client = mario, Description = "No cooling", Type = RepairType.Repair, InsertedAt = On(12), PdfPath = "repairs/1.pdf" };
        repair.ScheduleEntries.Add(new RepairScheduleEntry { Date = On(15), Installers = [new AppointmentInstaller { Installer = fitter }], Notes = "Bring gas" });
        repair.ScheduleEntries.Add(new RepairScheduleEntry { Date = On(8) });
        repair.FGasRecords.Add(new FGasRecord { GasType = "R410A", KilogramsOfGas = 0.5m, IsRefill = true, RecordedAt = On(15) });

        // Somebody else's, of every kind: none of it may show.
        var other = new Quote { Client = luigi, Number = 8, PdfPath = "quotes/8.pdf" };
        other.Attachments.Add(new QuoteAttachment { FileName = "other.jpg", FilePath = "quotes/8/other.jpg" });
        other.FGasRecords.Add(new FGasRecord { GasType = "R290", KilogramsOfGas = 1m });
        other.ScheduledInstallations.Add(new ScheduledInstallation { Date = On(11), ReportPdfPath = "installations/2.pdf" });
        var otherRepair = new Repair { Client = luigi, Description = "Noise", Type = RepairType.Repair, PdfPath = "repairs/2.pdf" };
        otherRepair.ScheduleEntries.Add(new RepairScheduleEntry { Date = On(9) });

        _db.AddRange(friend, mario, luigi, quote, repair, other, otherRepair);
        await _db.SaveChangesAsync();
        return (mario, quote, repair);
    }

    [Fact]
    public async Task Gathers_what_names_the_client_and_nothing_else()
    {
        var (mario, quote, repair) = await SeedAsync();

        var page = await Service().GetAsync(mario.Id);

        Assert.Equal(("C1", "Anna Bianchi"), (page.Client.Code, page.ReferredByClientName));
        Assert.Equal((quote.Id, 1), (Assert.Single(page.Quotes.Items).Id, page.Quotes.Total));
        Assert.Equal((repair.Id, 1), (Assert.Single(page.Repairs.Items).Id, page.Repairs.Total));
        Assert.Equal(["R410A", "R32"], page.FGasRecords!.Items.Select(f => f.GasType));
        Assert.Equal([$"#{repair.Id}", "7/2.1"], page.FGasRecords.Items.Select(f => f.Reference));
    }

    [Fact]
    public async Task Installations_and_repair_visits_are_one_list_latest_first()
    {
        var (mario, quote, repair) = await SeedAsync();
        var installation = Assert.Single(quote.ScheduledInstallations);

        var appointments = (await Service().GetAsync(mario.Id)).Appointments;

        Assert.Equal(3, appointments.Total);
        Assert.Equal([On(15), On(10), On(8)], appointments.Items.Select(a => a.Date));
        var visit = appointments.Items[0];
        Assert.Equal((ClientAppointmentKind.RepairVisit, repair.Id, $"#{repair.Id}", null, "Bring gas"), (visit.Kind, visit.RecordId, visit.Reference, visit.Slot, visit.Notes));
        Assert.Equal(["Bruno"], visit.Installers);
        var installed = appointments.Items[1];
        Assert.Equal((ClientAppointmentKind.Installation, installation.Id, "7/2.1", DaySlotCodes.Morning, "Third floor"),
            (installed.Kind, installed.RecordId, installed.Reference, installed.Slot, installed.Notes));
        Assert.Equal(["Aldo", "Bruno"], installed.Installers);
        Assert.Empty(appointments.Items[2].Installers);
    }

    [Fact]
    public async Task Documents_name_their_record_and_never_the_stored_path()
    {
        var (mario, quote, repair) = await SeedAsync();
        var installation = Assert.Single(quote.ScheduledInstallations);
        var attachment = Assert.Single(quote.Attachments);

        var documents = (await Service().GetAsync(mario.Id)).Documents;

        Assert.Equal(
            [
                new ClientDocumentDto(ClientDocumentKind.RepairPdf, repair.Id, null, $"#{repair.Id}", null, On(12)),
                new ClientDocumentDto(ClientDocumentKind.InstallationPdf, installation.Id, null, "7/2.1", null, On(10)),
                new ClientDocumentDto(ClientDocumentKind.QuoteAttachment, quote.Id, attachment.Id, "7/2.1", "site.jpg", On(3)),
                new ClientDocumentDto(ClientDocumentKind.QuotePdf, quote.Id, null, "7/2.1", null, On(1)),
            ],
            documents.Items);
        Assert.Equal(4, documents.Total);
    }

    [Fact]
    public async Task Only_the_records_of_the_callers_stores_show()
    {
        var (mario, _, _) = await SeedAsync();

        await using var otherStore = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, 2), _database);
        var there = await Service(otherStore).GetAsync(mario.Id);
        Assert.Equal((0, 0, 0, 0, 0),
            (there.Quotes.Total, there.Appointments.Total, there.Repairs.Total, there.FGasRecords!.Total, there.Documents.Total));

        await using var otherCompany = TestDb.Create(FixedTenantContext.For(2, 1), _database);
        await Assert.ThrowsAsync<NotFoundException>(() => Service(otherCompany).GetAsync(mario.Id));
    }

    [Fact]
    public async Task The_total_counts_past_the_rows_sent()
    {
        var client = new Client { Code = "BIG", FullName = "Condominio Aurora" };
        var repair = new Repair { Client = client, Description = "Yearly checks", Type = RepairType.Revision };
        var visits = ClientOverviewService.RecordsPerKind + 5;
        for (var i = 0; i < visits; i++)
        {
            repair.ScheduleEntries.Add(new RepairScheduleEntry { Date = On(1).AddDays(i) });
        }
        _db.Repairs.Add(repair);
        await _db.SaveChangesAsync();

        var appointments = (await Service().GetAsync(client.Id)).Appointments;

        Assert.Equal((ClientOverviewService.RecordsPerKind, visits), (appointments.Items.Count, appointments.Total));
        Assert.Equal(On(1).AddDays(visits - 1), appointments.Items[0].Date);
    }

    [Fact]
    public async Task F_Gas_records_are_left_out_while_the_module_is_off()
    {
        var (mario, _, _) = await SeedAsync();

        var page = await Service(modules: new NoModules()).GetAsync(mario.Id);

        Assert.Null(page.FGasRecords);
        Assert.Equal(1, page.Quotes.Total);
    }

    [Fact]
    public async Task A_missing_client_is_not_found() =>
        await Assert.ThrowsAsync<NotFoundException>(() => Service().GetAsync(404));

    private sealed class NoModules : IModuleSwitches
    {
        public bool IsEnabled(string module) => false;

        public IReadOnlyList<string> Enabled => [];
    }
}
