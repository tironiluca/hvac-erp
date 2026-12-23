using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>
/// A client's data export: everything that names them — and nothing about anybody else — with the
/// export itself written to the audit trail.
/// </summary>
public class ClientDataExportTests
{
    private readonly string _database = $"client-export-{Guid.NewGuid():N}";
    private readonly AppDbContext _db;
    private readonly FakeCurrentUser _admin = new("admin@example.com", "00000000-0000-0000-0000-00000000000a", UserRole.Admin);

    public ClientDataExportTests()
    {
        _db = TestDb.Create(databaseName: _database, user: _admin);
    }

    private ClientDataService Service(AppDbContext? db = null, FakeCurrentUser? user = null)
    {
        db ??= _db;
        user ??= _admin;
        return new ClientDataService(
            db,
            new ClientService(db, new FakeCurrentUser()),
            new QuoteService(db, new QuoteNumberingService(db), new QuotePricingService(db), user),
            new RepairService(db, user),
            new InstallationService(db, user, new RecordingCalendarNotifier()),
            new FGasRecordService(db, new FakeCurrentUser(), TimeProvider.System),
            user,
            TimeProvider.System);
    }

    private async Task<(Client Mario, Client Luigi)> SeedAsync()
    {
        var friend = new Client { Code = "C0", FullName = "Anna Bianchi" };
        var mario = new Client { Code = "C1", FullName = "Mario Rossi", Phone = "02 123", ReferredByClient = friend };
        var luigi = new Client { Code = "C2", FullName = "Luigi Verdi" };
        _db.Clients.AddRange(friend, mario, luigi);

        var quote = new Quote { Client = mario, Number = 7, FinalPrice = 1800m, CurrentStatus = QuoteStatusCodes.Confirmed };
        quote.Attachments.Add(new QuoteAttachment { FileName = "site.jpg", FilePath = "quotes/1/site.jpg" });
        var other = new Quote { Client = luigi, Number = 8 };
        _db.Quotes.AddRange(quote, other);
        _db.ErpOrderExports.Add(new ErpOrderExport { Quote = quote, Connector = "Mock", PayloadJson = """{"customer":{"name":"Mario Rossi"}}""" });
        _db.ScheduledInstallations.Add(new ScheduledInstallation { Quote = quote, Date = DateTime.UtcNow.AddDays(3) });
        _db.FGasRecords.Add(new FGasRecord { Quote = quote, GasType = "R32", KilogramsOfGas = 1.2m });

        var repair = new Repair { Client = mario, Description = "No cooling", Type = RepairType.Repair };
        _db.Repairs.AddRange(repair, new Repair { Client = luigi, Description = "Noise", Type = RepairType.Repair });
        _db.FGasRecords.Add(new FGasRecord { Repair = repair, GasType = "R410A", KilogramsOfGas = 0.5m, IsRefill = true });
        await _db.SaveChangesAsync();
        return (mario, luigi);
    }

    [Fact]
    public async Task Exports_everything_that_names_the_client_and_nothing_else()
    {
        var (mario, _) = await SeedAsync();

        var export = await Service().ExportAsync(mario.Id);

        Assert.Equal(("C1", "Mario Rossi", "02 123"), (export.Client.Code, export.Client.FullName, export.Client.Phone));
        Assert.Equal("C0", export.ReferredByClientCode);
        Assert.Equal(7, Assert.Single(export.Quotes).Number);
        Assert.Equal("site.jpg", Assert.Single(export.Quotes[0].Attachments).FileName);
        Assert.Equal("Mario Rossi", Assert.Single(export.ErpOrders).Payload.GetProperty("customer").GetProperty("name").GetString());
        Assert.Equal("No cooling", Assert.Single(export.Repairs).Description);
        Assert.Single(export.Installations);
        Assert.Equal(["R32", "R410A"], export.FGasRecords.Select(f => f.GasType).Order());
        Assert.Equal("admin@example.com", export.ExportedBy);
    }

    [Fact]
    public async Task The_export_is_recorded_in_the_audit_trail()
    {
        var (mario, _) = await SeedAsync();

        await Service().ExportAsync(mario.Id);

        var entry = await _db.AuditEntries.SingleAsync(e => e.Action == AuditActions.Exported);
        Assert.Equal((nameof(Client), mario.Id.ToString(), "admin@example.com"), (entry.Entity, entry.EntityKey, entry.UserName));
        Assert.Equal(("00000000-0000-0000-0000-00000000000a", "{}"), (entry.UserId, entry.Changes));
        Assert.Equal(Tenant.DefaultId, entry.TenantId);
    }

    [Fact]
    public async Task A_view_narrower_than_every_store_is_refused()
    {
        var (mario, _) = await SeedAsync();
        _db.Stores.AddRange(new Store { Id = 1, Name = "Centre" }, new Store { Id = 2, Name = "Airport" });
        await _db.SaveChangesAsync();

        // Working in store 1 only, the records of store 2 would be missing.
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => Service().ExportAsync(mario.Id));
        Assert.Contains("1 of the company's 2 stores", error.Message);
        Assert.False(await _db.AuditEntries.AnyAsync(e => e.Action == AuditActions.Exported));

        await using var everywhere = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, [1, 2], 1), _database, _admin);
        var export = await Service(everywhere).ExportAsync(mario.Id);
        Assert.Equal(mario.Id, export.Client.Id);
    }

    [Fact]
    public async Task Only_an_admin_exports_and_a_missing_client_is_not_found()
    {
        var (mario, _) = await SeedAsync();

        var sales = new FakeCurrentUser(role: UserRole.Sales);
        await Assert.ThrowsAsync<ForbiddenException>(() => Service(user: sales).ExportAsync(mario.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => Service().ExportAsync(404));
    }
}
