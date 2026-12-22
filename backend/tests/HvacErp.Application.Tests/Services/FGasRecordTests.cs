using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>Adding an F-Gas record: its refrigerant, what each type asks for, and the certificates it keeps.</summary>
public class FGasRecordTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly FGasRecordService _sut;
    private readonly Installer _aldo = new() { Name = "Aldo", FGasCertificateNumber = "P-1", FGasCertificateExpiresOn = Day(22) };
    private readonly Tenant _company;
    private readonly int _repairId;

    public FGasRecordTests()
    {
        TestDb.SeedFGasLookups(_db);
        var clock = new FixedClock(new DateTimeOffset(2026, 12, 22, 15, 0, 0, TimeSpan.Zero));
        _sut = new FGasRecordService(_db, new FakeCurrentUser(), clock);
        _company = new Tenant { Id = _db.Tenant.RequireTenantId(), Name = "Alfa", FGasCertificateNumber = "C-1", FGasCertificateExpiresOn = Day(21) };
        var repair = new Repair { Client = new Client { Code = "C1", FullName = "Mario Rossi" }, Description = "Leak", Type = RepairType.Repair };
        _db.AddRange(_company, _aldo, repair);
        _db.SaveChanges();
        _repairId = repair.Id;
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static DateTime Day(int day) => new(2026, 12, day, 0, 0, 0, DateTimeKind.Utc);

    private Task<FGasRecordDto> Add(string gas, string type, decimal kilograms, int? technician = null, bool? leak = null) =>
        _sut.CreateAsync(new UpsertFGasRecordRequest(null, _repairId, gas, type, kilograms, false, technician, leak));

    [Theory]
    [InlineData("R410A")]
    [InlineData(" r-410a ")]
    [InlineData("R 410 a")]
    public async Task The_gas_is_one_of_the_list_however_it_is_written(string gas)
    {
        var record = await Add(gas, FGasRecordTypeCodes.TopUp, 1.5m);

        Assert.Equal(("R410A", 3.132m), (record.GasType, record.Co2EquivalentTonnes));
    }

    [Theory]
    [InlineData("R99")]
    [InlineData("")]
    [InlineData("R404A")] // retired
    public async Task An_unknown_or_retired_gas_is_refused(string gas) =>
        await Assert.ThrowsAsync<BusinessRuleException>(() => Add(gas, FGasRecordTypeCodes.TopUp, 1m));

    [Fact]
    public async Task A_record_keeps_its_co2_equivalent_when_the_potential_is_revised()
    {
        var before = await Add("R32", FGasRecordTypeCodes.InitialCharge, 2m);
        _db.Refrigerants.Single(r => r.Code == "R32").Gwp = 771m;
        _db.SaveChanges();
        await Add("R32", FGasRecordTypeCodes.InitialCharge, 2m);

        Assert.Equal(1.35m, before.Co2EquivalentTonnes);
        Assert.Equal([1.542m, 1.35m], (await _sut.ListRegisterAsync(new FGasRegisterQuery { Sort = "co2:desc" })).Items.Select(f => f.Co2EquivalentTonnes!.Value));
    }

    [Theory]
    [InlineData(FGasRecordTypeCodes.InitialCharge, 0, null)]
    [InlineData(FGasRecordTypeCodes.TopUp, -1, null)]
    [InlineData(FGasRecordTypeCodes.Recovery, -1, null)]
    [InlineData(FGasRecordTypeCodes.LeakCheck, 1, true)]
    [InlineData(FGasRecordTypeCodes.LeakCheck, 0, null)]
    [InlineData(FGasRecordTypeCodes.TopUp, 1, false)]
    [InlineData("Unknown", 1, null)]
    public async Task Each_type_says_what_it_needs(string type, int kilograms, bool? leak) =>
        await Assert.ThrowsAsync<BusinessRuleException>(() => Add("R32", type, kilograms, leak: leak));

    [Fact]
    public async Task What_is_recovered_or_checked_is_not_added_to_what_was_charged()
    {
        await Add("R32", FGasRecordTypeCodes.InitialCharge, 2m);
        await Add("R32", FGasRecordTypeCodes.TopUp, 0.5m);
        await Add("R32", FGasRecordTypeCodes.Recovery, 1.2m);
        await Add("R32", FGasRecordTypeCodes.Recovery, 0m); // found empty
        var check = await Add("R32", FGasRecordTypeCodes.LeakCheck, 0m, leak: true);

        Assert.True(check.LeakFound);
        Assert.Equal([new FGasTotalDto("R32", 5, 2.5m, 0.5m, 1.2m, 1.6875m)], await _sut.GetRegisterTotalsAsync(new FGasRegisterQuery()));
    }

    [Fact]
    public async Task A_record_keeps_the_certificates_valid_on_its_day()
    {
        // The technician's lasts until today, the company's ended yesterday.
        var record = await Add("R32", FGasRecordTypeCodes.TopUp, 1m, _aldo.Id);
        Assert.Equal(new FGasSignatureDto(_aldo.Id, "Aldo", "P-1", null), record.Signature);

        _aldo.FGasCertificateNumber = "P-2";
        _company.FGasCertificateExpiresOn = null;
        _db.SaveChanges();
        var later = await Add("R32", FGasRecordTypeCodes.TopUp, 1m, _aldo.Id);

        Assert.Equal(new FGasSignatureDto(_aldo.Id, "Aldo", "P-2", "C-1"), later.Signature);
        Assert.Equal(["P-1", "P-2"], (await _sut.ListRegisterAsync(new FGasRegisterQuery { TechnicianId = _aldo.Id }))
            .Items.Select(f => f.Signature.TechnicianCertificate).Order());
    }

    [Fact]
    public async Task The_technician_is_an_installer_in_use_and_then_cannot_be_deleted()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => Add("R32", FGasRecordTypeCodes.TopUp, 1m, 404));
        await Add("R32", FGasRecordTypeCodes.TopUp, 1m, _aldo.Id);
        _aldo.Active = false;
        _db.SaveChanges();

        await Assert.ThrowsAsync<BusinessRuleException>(() => Add("R32", FGasRecordTypeCodes.TopUp, 1m, _aldo.Id));
        await Assert.ThrowsAnyAsync<Exception>(() => new ReferenceListService(_db).DeleteInstallerAsync(_aldo.Id));
        Assert.Single(_db.Installers);
    }

    [Fact]
    public async Task An_installer_s_certificate_is_saved_and_its_expiry_needs_the_number()
    {
        var lists = new ReferenceListService(_db);
        var saved = await lists.CreateInstallerAsync(new UpsertInstallerRequest("Bruno", null, null, null, null, true, " P-9 ", Day(31)));

        Assert.Equal(("P-9", Day(31)), (saved.FGasCertificateNumber, saved.FGasCertificateExpiresOn!.Value));
        await Assert.ThrowsAsync<BusinessRuleException>(
            () => lists.UpdateInstallerAsync(saved.Id, new UpsertInstallerRequest("Bruno", null, null, null, null, true, " ", Day(31))));
    }
}
