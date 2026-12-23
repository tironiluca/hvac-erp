using Microsoft.EntityFrameworkCore;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>
/// The company's reference lists (installers, operators, client sources): paged lists, validation,
/// retiring an entry, and deletes refused while a record names it.
/// </summary>
public class ReferenceListTests
{
    private readonly string _database = $"reference-lists-{Guid.NewGuid():N}";
    private readonly AppDbContext _db;
    private readonly ReferenceListService _sut;

    public ReferenceListTests()
    {
        _db = TestDb.Create(databaseName: _database);
        _sut = new ReferenceListService(_db);
    }

    [Fact]
    public async Task Installers_page_by_name_filter_by_active_and_search_name_email_and_mobile()
    {
        await _sut.CreateInstallerAsync(new UpsertInstallerRequest("Rossi", "333 111", null, null, 1));
        await _sut.CreateInstallerAsync(new UpsertInstallerRequest("Bianchi", null, "luca@example.test", "North", 2));
        await _sut.CreateInstallerAsync(new UpsertInstallerRequest("Verdi", null, null, null, null, Active: false));

        var all = await _sut.ListInstallersAsync(new InstallerListQuery());
        Assert.Equal(["Bianchi", "Rossi", "Verdi"], all.Items.Select(i => i.Name));
        Assert.Equal(3, all.Total);

        var active = await _sut.ListInstallersAsync(new InstallerListQuery { Active = true });
        Assert.Equal(["Bianchi", "Rossi"], active.Items.Select(i => i.Name));
        var retired = await _sut.ListInstallersAsync(new InstallerListQuery { Active = false });
        Assert.Equal(["Verdi"], retired.Items.Select(i => i.Name));

        Assert.Equal(["Bianchi"], (await _sut.ListInstallersAsync(new InstallerListQuery { Search = "LUCA@" })).Items.Select(i => i.Name));
        Assert.Equal(["Rossi"], (await _sut.ListInstallersAsync(new InstallerListQuery { Search = "333" })).Items.Select(i => i.Name));

        var byCrew = await _sut.ListInstallersAsync(new InstallerListQuery { Sort = "crew:desc" });
        Assert.Equal(["Bianchi", "Rossi", "Verdi"], byCrew.Items.Select(i => i.Name));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ListInstallersAsync(new InstallerListQuery { Sort = "mobile" }));
    }

    [Fact]
    public async Task An_installer_is_trimmed_validated_and_unique_by_name()
    {
        var created = await _sut.CreateInstallerAsync(new UpsertInstallerRequest("  Rossi ", " 333 ", " ", " Team A ", 3));
        Assert.Equal(("Rossi", "333", null, "Team A", 3, true), (created.Name, created.Mobile, created.Email, created.Department, created.Crew, created.Active));

        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateInstallerAsync(new UpsertInstallerRequest(" ", null, null, null, null)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateInstallerAsync(new UpsertInstallerRequest("Neri", null, null, null, 0)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateInstallerAsync(new UpsertInstallerRequest("Neri", null, null, null, 100)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateInstallerAsync(new UpsertInstallerRequest("Neri", null, "not-an-address", null, null)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateInstallerAsync(new UpsertInstallerRequest(new string('x', 101), null, null, null, null)));
        await Assert.ThrowsAsync<ConflictException>(() => _sut.CreateInstallerAsync(new UpsertInstallerRequest("ROSSI", null, null, null, null)));

        // Saving under its own name is not a clash; retiring keeps the row.
        var retired = await _sut.UpdateInstallerAsync(created.Id, new UpsertInstallerRequest("Rossi", null, null, null, null, Active: false));
        Assert.False(retired.Active);
        Assert.Null(retired.Crew);
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.UpdateInstallerAsync(404, new UpsertInstallerRequest("X", null, null, null, null)));
    }

    [Fact]
    public async Task An_installer_works_for_every_store_or_for_one()
    {
        _db.Stores.AddRange(
            new Store { Id = 1, Name = "Centre" }, new Store { Id = 2, Name = "Airport" }, new Store { Id = 3, Name = "Closed", IsActive = false });
        await _db.SaveChangesAsync();
        var everywhere = await _sut.CreateInstallerAsync(new UpsertInstallerRequest("Anna", null, null, null, null));
        var centre = await _sut.CreateInstallerAsync(new UpsertInstallerRequest("Bruno", null, null, null, 1, StoreId: 1));
        var airport = await _sut.CreateInstallerAsync(new UpsertInstallerRequest("Carla", null, null, null, 1, StoreId: 2));
        Assert.Equal((null, null), (everywhere.StoreId, everywhere.StoreName));
        Assert.Equal((2, "Airport"), (airport.StoreId, airport.StoreName));

        // Who works for a store: its own and those of every store.
        Assert.Equal(["Anna", "Carla"], (await _sut.ListInstallersAsync(new InstallerListQuery { StoreId = 2 })).Items.Select(i => i.Name));
        Assert.Equal(["Carla", "Bruno", "Anna"], (await _sut.ListInstallersAsync(new InstallerListQuery { Sort = "store" })).Items.Select(i => i.Name));

        await Assert.ThrowsAsync<NotFoundException>(() => _sut.CreateInstallerAsync(new UpsertInstallerRequest("Dino", null, null, null, null, StoreId: 404)));
        var closed = await Assert.ThrowsAsync<BusinessRuleException>(() =>
            _sut.CreateInstallerAsync(new UpsertInstallerRequest("Dino", null, null, null, null, StoreId: 3)));
        Assert.Contains("Closed", closed.Message);

        // A store closed since stays on those who have it; leaving it out sends them back to every store.
        (await _db.Stores.SingleAsync(s => s.Id == 1)).IsActive = false;
        await _db.SaveChangesAsync();
        Assert.Equal("Centre", (await _sut.UpdateInstallerAsync(centre.Id, new UpsertInstallerRequest("Bruno", null, null, null, 2, StoreId: 1))).StoreName);
        Assert.Null((await _sut.UpdateInstallerAsync(centre.Id, new UpsertInstallerRequest("Bruno", null, null, null, 2))).StoreName);
        Assert.Equal([null, null, (string?)"Airport"], (await new LookupService(_db).GetInstallersAsync()).Select(i => i.StoreName));
    }

    [Fact]
    public async Task An_installer_named_on_a_repair_visit_installation_or_member_cannot_be_deleted()
    {
        var free = await _sut.CreateInstallerAsync(new UpsertInstallerRequest("Free", null, null, null, null));
        var onVisit = await _sut.CreateInstallerAsync(new UpsertInstallerRequest("On a visit", null, null, null, null));
        var onInstallation = await _sut.CreateInstallerAsync(new UpsertInstallerRequest("On an installation", null, null, null, null));
        var onMember = await _sut.CreateInstallerAsync(new UpsertInstallerRequest("A member", null, null, null, null));

        var client = TestDb.AddClient(_db);
        var quote = new Quote { Client = client, Number = 1 };
        var repair = new Repair { Client = client, Description = "Leak", Type = RepairType.Repair };
        _db.Quotes.Add(quote);
        _db.Repairs.Add(repair);
        await _db.SaveChangesAsync();
        _db.RepairScheduleEntries.Add(new RepairScheduleEntry { RepairId = repair.Id, Installers = [new AppointmentInstaller { InstallerId = onVisit.Id }], Date = DateTime.UtcNow });
        var installation = new ScheduledInstallation { QuoteId = quote.Id, Date = DateTime.UtcNow, Slot = DaySlotCodes.Morning };
        installation.Installers.Add(new AppointmentInstaller { InstallerId = onInstallation.Id });
        _db.ScheduledInstallations.Add(installation);
        _db.TenantMemberships.Add(new TenantMembership { UserId = Guid.NewGuid(), Role = UserRole.Sales, InstallerId = onMember.Id });
        await _db.SaveChangesAsync();

        foreach (var used in new[] { onVisit, onInstallation, onMember })
        {
            var error = await Assert.ThrowsAsync<ConflictException>(() => _sut.DeleteInstallerAsync(used.Id));
            Assert.Contains("inactive", error.Message);
        }

        await _sut.DeleteInstallerAsync(free.Id);
        Assert.False(await _db.Installers.AnyAsync(i => i.Id == free.Id));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.DeleteInstallerAsync(free.Id));
    }

    [Fact]
    public async Task Operators_are_unique_by_code_and_one_named_on_a_quote_cannot_be_deleted()
    {
        var anna = await _sut.CreateOperatorAsync(new UpsertOperatorRequest(" AN ", "Anna", 21, "anna@example.test"));
        var bruno = await _sut.CreateOperatorAsync(new UpsertOperatorRequest("BR", "Bruno", null, null));
        Assert.Equal(("AN", "Anna", 21, true), (anna.Code, anna.Name, anna.Extension, anna.Active));

        await Assert.ThrowsAsync<ConflictException>(() => _sut.CreateOperatorAsync(new UpsertOperatorRequest("an", "Another Anna", null, null)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateOperatorAsync(new UpsertOperatorRequest("CI", " ", null, null)));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateOperatorAsync(new UpsertOperatorRequest("CI", "Carla", -1, null)));

        var byCode = await _sut.ListOperatorsAsync(new ReferenceListQuery { Sort = "code:desc", Search = "" });
        Assert.Equal(["BR", "AN"], byCode.Items.Select(o => o.Code));
        Assert.Equal(["Anna"], (await _sut.ListOperatorsAsync(new ReferenceListQuery { Search = "an" })).Items.Select(o => o.Name));

        _db.Quotes.Add(new Quote { Client = TestDb.AddClient(_db), Number = 1, OperatorId = anna.Id });
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ConflictException>(() => _sut.DeleteOperatorAsync(anna.Id));
        await _sut.DeleteOperatorAsync(bruno.Id);
        Assert.Equal(["Anna"], (await _sut.ListOperatorsAsync(new ReferenceListQuery())).Items.Select(o => o.Name));
    }

    [Fact]
    public async Task Deleting_an_operator_needs_a_view_of_every_store()
    {
        _db.Stores.AddRange(new Store { Id = 1, Name = "Centre" }, new Store { Id = 2, Name = "Airport" });
        await _db.SaveChangesAsync();
        var anna = await _sut.CreateOperatorAsync(new UpsertOperatorRequest("AN", "Anna", null, null));

        // Working in store 1 only, a quote of store 2 naming Anna would be missed.
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.DeleteOperatorAsync(anna.Id));
        Assert.Contains("1 of the company's 2 stores", error.Message);

        await using var everywhere = TestDb.Create(FixedTenantContext.For(Tenant.DefaultId, [1, 2], 1), _database);
        await new ReferenceListService(everywhere).DeleteOperatorAsync(anna.Id);
        Assert.False(await everywhere.Operators.AnyAsync());
    }

    [Fact]
    public async Task Client_sources_are_unique_and_one_a_client_names_cannot_be_deleted()
    {
        var web = await _sut.CreateClientSourceAsync(new UpsertClientSourceRequest(" Web "));
        var fair = await _sut.CreateClientSourceAsync(new UpsertClientSourceRequest("Trade fair", Active: false));
        Assert.Equal(("Web", true), (web.Description, web.Active));
        await Assert.ThrowsAsync<ConflictException>(() => _sut.CreateClientSourceAsync(new UpsertClientSourceRequest("WEB")));
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.CreateClientSourceAsync(new UpsertClientSourceRequest("")));

        Assert.Equal(["Web"], (await _sut.ListClientSourcesAsync(new ReferenceListQuery { Active = true })).Items.Select(s => s.Description));
        Assert.Equal(["Trade fair", "Web"], (await _sut.ListClientSourcesAsync(new ReferenceListQuery())).Items.Select(s => s.Description));

        var client = TestDb.AddClient(_db);
        client.SourceId = web.Id;
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ConflictException>(() => _sut.DeleteClientSourceAsync(web.Id));
        await _sut.DeleteClientSourceAsync(fair.Id);

        var reactivated = await _sut.UpdateClientSourceAsync(web.Id, new UpsertClientSourceRequest("Website", Active: false));
        Assert.Equal(("Website", false), (reactivated.Description, reactivated.Active));
    }

    [Fact]
    public async Task Lookups_carry_the_active_flag_so_pickers_can_leave_retired_entries_out()
    {
        await _sut.CreateInstallerAsync(new UpsertInstallerRequest("Retired", null, null, null, null, Active: false));
        await _sut.CreateOperatorAsync(new UpsertOperatorRequest("AN", "Anna", null, null));
        await _sut.CreateClientSourceAsync(new UpsertClientSourceRequest("Old flyer", Active: false));
        var lookups = new LookupService(_db);

        Assert.False(Assert.Single(await lookups.GetInstallersAsync()).Active);
        Assert.True(Assert.Single(await lookups.GetOperatorsAsync()).Active);
        Assert.False(Assert.Single(await lookups.GetClientSourcesAsync()).Active);
    }
}
