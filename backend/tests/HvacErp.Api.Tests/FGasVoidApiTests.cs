using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Api.Tests;

/// <summary>An F-Gas record made in error, over HTTP: voided with a reason, never deleted.</summary>
public class FGasVoidApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const int TenantId = 84;
    private const int StoreId = 96;

    [Fact]
    public async Task A_record_is_voided_once_with_a_reason_and_cannot_be_deleted()
    {
        int quoteId;
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            using var system = db.AsSystem();
            db.Tenants.Add(new Tenant { Id = TenantId, Name = "Voids" });
            db.Stores.Add(new Store { Id = StoreId, TenantId = TenantId, Name = "Main" });
            var quote = db.Quotes.Add(new Quote
            {
                TenantId = TenantId, StoreId = StoreId, Number = 1, CurrentStatus = "Draft",
                Client = new Client { TenantId = TenantId, Code = "V1", FullName = "Voided Srl" },
            }).Entity;
            db.Refrigerants.Add(new Refrigerant { Code = "R32", Label = "R32", Gwp = 675m });
            db.FGasRecordTypes.Add(new FGasRecordType { Code = "InitialCharge", Label = "Initial charge", Movement = "Charge" });
            db.SaveChanges();
            quoteId = quote.Id;
        }
        var sales = factory.ClientAs("Sales", TenantId, StoreId.ToString());
        var added = await sales.PostAsJsonAsync("/api/fgas-records", new UpsertFGasRecordRequest(quoteId, null, "r-32", "InitialCharge", 1.2m, false));
        var record = (await added.Content.ReadFromJsonAsync<FGasRecordDto>())!;
        var url = $"/api/fgas-records/{record.Id}";
        Assert.Null(record.Void);
        Assert.Equal(("R32", "InitialCharge", 0.81m), (record.GasType, record.Type, record.Co2EquivalentTonnes));
        Assert.Equal(HttpStatusCode.BadRequest, (await sales.PostAsJsonAsync("/api/fgas-records", new { quoteId, gasType = "R99", type = "InitialCharge", kilogramsOfGas = 1 })).StatusCode);
        Assert.Equal([new RefrigerantDto("R32", "R32", 675m, null, 0, true)], (await sales.GetFromJsonAsync<List<RefrigerantDto>>("/api/lookups/refrigerants"))!);
        Assert.Equal([new FGasRecordTypeDto("InitialCharge", "Initial charge", "Charge", 0, true)],
            (await sales.GetFromJsonAsync<List<FGasRecordTypeDto>>("/api/lookups/fgas-record-types"))!);

        Assert.Equal(HttpStatusCode.BadRequest, (await sales.PostAsJsonAsync($"{url}/void", new { reason = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await factory.ClientAs("Admin", TenantId + 1000).PostAsJsonAsync($"{url}/void", new { reason = "x" })).StatusCode);

        var voided = await (await sales.PostAsJsonAsync($"{url}/void", new { reason = "Wrong gas" })).Content.ReadFromJsonAsync<FGasRecordDto>();
        Assert.Equal("Wrong gas", voided!.Void!.Reason);
        Assert.False(string.IsNullOrEmpty(voided.Void.VoidedBy));
        Assert.Equal(HttpStatusCode.Conflict, (await sales.PostAsJsonAsync($"{url}/void", new { reason = "Again" })).StatusCode);

        // The routes that would lose it: the record's own is gone, its quote's refuses.
        Assert.False((await sales.DeleteAsync(url)).IsSuccessStatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await factory.ClientAs("Admin", TenantId, StoreId.ToString()).DeleteAsync($"/api/quotes/{quoteId}")).StatusCode);

        var page = await sales.GetFromJsonAsync<PagedResult<FGasRegisterItemDto>>("/api/fgas-records/register?voided=true");
        Assert.Equal("Wrong gas", Assert.Single(page!.Items).Void!.Reason);
        Assert.Empty((await sales.GetFromJsonAsync<List<FGasTotalDto>>("/api/fgas-records/register/totals"))!);
    }
}
