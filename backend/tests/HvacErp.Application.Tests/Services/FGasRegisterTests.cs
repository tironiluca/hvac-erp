using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>The F-Gas register: records of quotes and repairs in one list, its filters, and the totals per gas.</summary>
public class FGasRegisterTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly FGasRecordService _sut;
    private readonly int _repairId;

    public FGasRegisterTests()
    {
        _sut = new FGasRecordService(_db, new FakeCurrentUser(name: "Ada"), TimeProvider.System);
        TestDb.SeedFGasLookups(_db);

        var mario = new Client { Code = "C1", FullName = "Mario Rossi" };
        var luigi = new Client { Code = "C2", FullName = "Luigi Verdi" };
        var quote = new Quote { Client = mario, Number = 41, Version = 2, Revision = 1 };
        quote.FGasRecords.Add(new FGasRecord { GasType = "R32", KilogramsOfGas = 1.2m, RecordedAt = On(1) });
        quote.FGasRecords.Add(new FGasRecord { GasType = "r32", KilogramsOfGas = 0.3m, IsRefill = true, RecordedAt = On(20) });
        var repair = new Repair { Client = luigi, Description = "No cooling", Type = RepairType.Repair };
        repair.FGasRecords.Add(new FGasRecord
        {
            GasType = "R410A", KilogramsOfGas = 0.5m, IsRefill = true, HasExtraCharge = true, RecordedAt = On(10),
        });
        _db.AddRange(quote, repair);
        _db.SaveChanges();
        _repairId = repair.Id;
    }

    private static DateTime On(int day) => new(2026, 6, day, 9, 0, 0, DateTimeKind.Utc);

    private async Task<decimal[]> Kilograms(FGasRegisterQuery query) =>
        [.. (await _sut.ListRegisterAsync(query)).Items.Select(f => f.KilogramsOfGas)];

    [Fact]
    public async Task Lists_the_records_of_quotes_and_repairs_together_newest_first()
    {
        var page = await _sut.ListRegisterAsync(new FGasRegisterQuery());

        Assert.Equal(3, page.Total);
        Assert.Equal(
            [("Mario Rossi", "41/2.1"), ("Luigi Verdi", $"#{_repairId}"), ("Mario Rossi", "41/2.1")],
            page.Items.Select(f => (f.ClientName, f.Reference)));
        var onRepair = page.Items[1];
        Assert.Equal((null, _repairId, "R410A", FGasRecordTypeCodes.TopUp, true),
            (onRepair.QuoteId, onRepair.RepairId, onRepair.GasType, onRepair.Type, onRepair.HasExtraCharge));
    }

    [Theory]
    [InlineData("recordedAt", new[] { 1.2, 0.5, 0.3 })]
    [InlineData("client", new[] { 0.5, 1.2, 0.3 })]
    [InlineData("gas:desc", new[] { 0.5, 1.2, 0.3 })]
    [InlineData("kilograms", new[] { 0.3, 0.5, 1.2 })]
    public async Task Sorts_by_the_columns_it_shows(string sort, double[] expected)
    {
        Assert.Equal(expected.Select(k => (decimal)k), await Kilograms(new FGasRegisterQuery { Sort = sort }));
    }

    [Fact]
    public async Task Searches_the_client_the_gas_and_the_quote_or_repair_number()
    {
        Assert.Equal([0.3m, 1.2m], await Kilograms(new FGasRegisterQuery { Search = "rossi" }));
        Assert.Equal([0.5m], await Kilograms(new FGasRegisterQuery { Search = "c2" }));
        Assert.Equal([0.5m], await Kilograms(new FGasRegisterQuery { Search = "410" }));
        Assert.Equal([0.3m, 1.2m], await Kilograms(new FGasRegisterQuery { Search = "41", GasType = "R32" }));
        Assert.Equal([0.5m], await Kilograms(new FGasRegisterQuery { Search = $"#{_repairId}" }));
    }

    [Fact]
    public async Task Filters_by_moment_gas_and_kind()
    {
        // From is inclusive, to is not.
        Assert.Equal([0.5m, 1.2m], await Kilograms(new FGasRegisterQuery { From = On(1), To = On(20) }));
        Assert.Equal([0.3m, 1.2m], await Kilograms(new FGasRegisterQuery { GasType = " r32 " }));
        Assert.Equal([1.2m], await Kilograms(new FGasRegisterQuery { Type = FGasRecordTypeCodes.InitialCharge }));
        Assert.Equal([0.3m, 0.5m], await Kilograms(new FGasRegisterQuery { Type = FGasRecordTypeCodes.TopUp }));
        Assert.Empty(await Kilograms(new FGasRegisterQuery { StoreId = 99 }));
    }

    [Fact]
    public async Task Adds_up_each_gas_whatever_its_case_and_whichever_gas_is_filtered()
    {
        FGasTotalDto[] every = [new("R32", 2, 1.5m, 0.3m, 0m, null), new("R410A", 1, 0.5m, 0.5m, 0m, null)];

        Assert.Equal(every, await _sut.GetRegisterTotalsAsync(new FGasRegisterQuery()));
        Assert.Equal(every, await _sut.GetRegisterTotalsAsync(new FGasRegisterQuery { GasType = "R410A", Size = 1 }));
        Assert.Equal([new FGasTotalDto("R32", 1, 0.3m, 0.3m, 0m, null)], await _sut.GetRegisterTotalsAsync(new FGasRegisterQuery { From = On(11) }));
    }

    [Fact]
    public async Task A_voided_record_stays_marked_and_no_longer_counts()
    {
        var wrong = _db.FGasRecords.Single(f => f.KilogramsOfGas == 0.3m);

        var answer = await _sut.VoidAsync(wrong.Id, new VoidFGasRecordRequest("  Typed twice "));

        Assert.Equal(("Typed twice", "Ada", 0.3m), (answer.Void!.Reason, answer.Void.VoidedBy, answer.KilogramsOfGas));
        var listed = (await _sut.ListRegisterAsync(new FGasRegisterQuery())).Items;
        Assert.Equal([(0.3m, "Typed twice"), (0.5m, null), (1.2m, (string?)null)], listed.Select(f => (f.KilogramsOfGas, f.Void?.Reason)));
        Assert.Equal([0.3m], await Kilograms(new FGasRegisterQuery { Voided = true }));
        Assert.Equal([0.5m, 1.2m], await Kilograms(new FGasRegisterQuery { Voided = false }));
        FGasTotalDto[] counted = [new("R32", 1, 1.2m, 0m, 0m, null), new("R410A", 1, 0.5m, 0.5m, 0m, null)];
        Assert.Equal(counted, await _sut.GetRegisterTotalsAsync(new FGasRegisterQuery()));
        Assert.Equal(counted, await _sut.GetRegisterTotalsAsync(new FGasRegisterQuery { Voided = true }));
        Assert.Equal([true, false], (await _sut.GetForQuoteAsync(wrong.QuoteId!.Value)).Select(f => f.Void is not null));
    }

    [Fact]
    public async Task A_void_needs_a_reason_and_happens_once()
    {
        var id = _db.FGasRecords.First().Id;

        foreach (var reason in new[] { " ", null!, new string('x', 501) })
        {
            await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.VoidAsync(id, new VoidFGasRecordRequest(reason)));
        }
        await _sut.VoidAsync(id, new VoidFGasRecordRequest("Wrong gas"));
        await Assert.ThrowsAsync<ConflictException>(() => _sut.VoidAsync(id, new VoidFGasRecordRequest("Again")));
        await Assert.ThrowsAsync<NotFoundException>(() => _sut.VoidAsync(404, new VoidFGasRecordRequest("x")));
        Assert.Single(_db.FGasRecordVoids);
    }

    [Fact]
    public async Task Refuses_a_sort_it_does_not_offer()
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ListRegisterAsync(new FGasRegisterQuery { Sort = "gasType" }));
    }
}
