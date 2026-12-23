using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.DependencyInjection;
using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Api.Tests;

/// <summary>
/// The quote, repair, installation and F-Gas register lists' paging contract over HTTP (query binding, filters, the
/// 400s), the store column and filter, and the installation calendar's bounded window. Seeded in a
/// company of their own with a second store whose rows only a two-store caller sees.
/// </summary>
public class ListsApiTests : IClassFixture<ApiFactory>
{
    private const int TenantId = 61;
    private const int StoreId = 71;
    private const int BranchId = 72;
    private static readonly JsonSerializerOptions Json = new(JsonSerializerOptions.Web) { Converters = { new JsonStringEnumConverter() } };
    private static DateTime On(int day) => new(2026, 12, day, 0, 0, 0, DateTimeKind.Utc);

    private readonly ApiFactory _factory;

    public ListsApiTests(ApiFactory factory)
    {
        _factory = factory;
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        using var system = db.AsSystem();
        if (db.Tenants.Any(t => t.Id == TenantId))
        {
            return;
        }

        db.Tenants.Add(new Tenant { Id = TenantId, Name = "Lists" });
        if (!db.RepairStatuses.Any(s => s.Code == RepairStatusCodes.AwaitingPayment))
        {
            db.RepairStatuses.Add(new RepairStatus { Code = RepairStatusCodes.AwaitingPayment, Label = "Awaiting payment" });
        }
        db.Stores.AddRange(
            new Store { Id = StoreId, TenantId = TenantId, Name = "Main" },
            new Store { Id = BranchId, TenantId = TenantId, Name = "Branch" });
        var client = new Client { TenantId = TenantId, Code = "L1", FullName = "Lista Srl", City = "Bergamo" };
        db.Clients.Add(client);
        Quote AddQuote(int number, string status) => db.Quotes.Add(new Quote
        {
            TenantId = TenantId, StoreId = StoreId, Client = client, Number = number, Version = 1,
            CurrentStatus = status, CreatedAt = On(number),
        }).Entity;
        AddQuote(1, QuoteStatusCodes.Draft);
        var second = AddQuote(2, QuoteStatusCodes.Confirmed);
        var third = AddQuote(3, QuoteStatusCodes.Confirmed);
        db.Repairs.AddRange(
            new Repair { TenantId = TenantId, StoreId = StoreId, Client = client, Description = "Leak", Type = RepairType.Repair, Urgent = true },
            new Repair { TenantId = TenantId, StoreId = StoreId, Client = client, Description = "Yearly check", Type = RepairType.Revision });
        db.ScheduledInstallations.AddRange(
            new ScheduledInstallation { TenantId = TenantId, StoreId = StoreId, Quote = second, Date = On(4), ReportPdfPath = "installations/2.pdf" },
            new ScheduledInstallation { TenantId = TenantId, StoreId = StoreId, Quote = third, Date = On(20) });
        // The branch: one of each, numbered in its own series.
        var branchQuote = db.Quotes.Add(new Quote
        {
            TenantId = TenantId, StoreId = BranchId, Client = client, Number = 1, Version = 1,
            CurrentStatus = QuoteStatusCodes.Confirmed, CreatedAt = On(5),
        }).Entity;
        db.Repairs.Add(new Repair { TenantId = TenantId, StoreId = BranchId, Client = client, Description = "Branch boiler", Type = RepairType.Repair });
        db.ScheduledInstallations.Add(new ScheduledInstallation { TenantId = TenantId, StoreId = BranchId, Quote = branchQuote, Date = On(6) });
        db.FGasRecords.AddRange(
            new FGasRecord { TenantId = TenantId, StoreId = StoreId, Quote = second, GasType = "R32", KilogramsOfGas = 1.2m, RecordedAt = On(4) },
            new FGasRecord { TenantId = TenantId, StoreId = BranchId, Quote = branchQuote, GasType = "R410A", KilogramsOfGas = 0.4m, IsRefill = true, RecordedAt = On(6) });
        db.SaveChanges();
    }

    private HttpClient Caller() => _factory.ClientAs("Warehouse", TenantId, StoreId.ToString());

    /// <summary>A member of both stores with neither selected: the lists mix them.</summary>
    private HttpClient BothStores() => _factory.ClientAs("Warehouse", TenantId, $"{StoreId},{BranchId}");

    [Fact]
    public async Task A_caller_in_two_stores_sees_each_row_s_store_and_filters_to_either()
    {
        var quotes = await BothStores().GetFromJsonAsync<PagedResult<QuoteListItemDto>>("/api/quotes?sort=store");
        var branchQuotes = await BothStores().GetFromJsonAsync<PagedResult<QuoteListItemDto>>($"/api/quotes?storeId={BranchId}");
        var mainRepairs = await BothStores().GetFromJsonAsync<PagedResult<RepairListItemDto>>($"/api/repairs?storeId={StoreId}", Json);
        var branchRepairs = await BothStores().GetFromJsonAsync<PagedResult<RepairListItemDto>>($"/api/repairs?storeId={BranchId}", Json);
        var branchInstallations = await BothStores().GetFromJsonAsync<PagedResult<InstallationListItemDto>>(
            $"/api/installations?storeId={BranchId}");

        Assert.Equal(["Branch", "Main", "Main", "Main"], quotes!.Items.Select(q => q.StoreName));
        Assert.Equal(BranchId, quotes.Items[0].StoreId);
        Assert.Equal([(BranchId, "Branch")], branchQuotes!.Items.Select(q => (q.StoreId, q.StoreName)));
        Assert.Equal(2, mainRepairs!.Total);
        Assert.All(mainRepairs.Items, r => Assert.Equal("Main", r.StoreName));
        Assert.Equal(["Branch boiler"], branchRepairs!.Items.Select(r => r.Description));
        Assert.Equal([(BranchId, "Branch", "1/1")], branchInstallations!.Items.Select(i => (i.StoreId, i.StoreName, i.QuoteNumber)));
    }

    [Fact]
    public async Task A_caller_in_one_store_never_sees_the_other_even_when_filtering_for_it()
    {
        var quotes = await Caller().GetFromJsonAsync<PagedResult<QuoteListItemDto>>("/api/quotes");
        var branchQuotes = await Caller().GetFromJsonAsync<PagedResult<QuoteListItemDto>>($"/api/quotes?storeId={BranchId}");
        var branchRepairs = await Caller().GetFromJsonAsync<PagedResult<RepairListItemDto>>($"/api/repairs?storeId={BranchId}", Json);
        var branchInstallations = await Caller().GetFromJsonAsync<PagedResult<InstallationListItemDto>>(
            $"/api/installations?storeId={BranchId}");

        Assert.All(quotes!.Items, q => Assert.Equal((StoreId, "Main"), (q.StoreId, q.StoreName)));
        Assert.Equal((0, 0, 0), (branchQuotes!.Total, branchRepairs!.Total, branchInstallations!.Total));
    }

    [Fact]
    public async Task The_fgas_register_lists_and_adds_up_the_records_of_the_caller_s_stores()
    {
        const string url = "/api/fgas-records/register";
        var both = await BothStores().GetFromJsonAsync<PagedResult<FGasRegisterItemDto>>($"{url}?sort=kilograms:desc");
        var decemberFive = await BothStores().GetFromJsonAsync<PagedResult<FGasRegisterItemDto>>(
            $"{url}?from=2026-12-05T00:00:00Z&to=2026-12-07T00:00:00Z&type=TopUp&gasType=r410a");
        var totals = await BothStores().GetFromJsonAsync<List<FGasTotalDto>>($"{url}/totals?gasType=R32");
        var branchFromMain = await Caller().GetFromJsonAsync<PagedResult<FGasRegisterItemDto>>($"{url}?storeId={BranchId}");
        var unknownSort = await Caller().GetAsync($"{url}?sort=price");

        Assert.Equal([("Main", "2/1", "Lista Srl"), ("Branch", "1/1", "Lista Srl")], both!.Items.Select(f => (f.StoreName, f.Reference, f.ClientName)));
        Assert.Equal([0.4m], decemberFive!.Items.Select(f => f.KilogramsOfGas));
        Assert.Equal([new FGasTotalDto("R32", 1, 1.2m, 0m, 0m, null), new FGasTotalDto("R410A", 1, 0.4m, 0.4m, 0m, null)], totals!);
        Assert.Equal(0, branchFromMain!.Total);
        Assert.Equal(HttpStatusCode.BadRequest, unknownSort.StatusCode);
    }

    [Fact]
    public async Task Quotes_page_with_their_filters_and_sort()
    {
        var page = await Caller().GetFromJsonAsync<PagedResult<QuoteListItemDto>>("/api/quotes?status=Confirmed&sort=number:desc&size=1");

        Assert.Equal((2, 1, 1), (page!.Total, page.Page, page.Size));
        Assert.Equal(("Lista Srl", 3), (page.Items[0].ClientName, page.Items[0].Number));
        var newest = await Caller().GetFromJsonAsync<PagedResult<QuoteListItemDto>>("/api/quotes?search=lista");
        Assert.Equal([3, 2, 1], newest!.Items.Select(q => q.Number));
    }

    [Fact]
    public async Task Repairs_page_with_their_filters()
    {
        var revisions = await Caller().GetFromJsonAsync<PagedResult<RepairListItemDto>>("/api/repairs?type=Revision", Json);
        var urgent = await Caller().GetFromJsonAsync<PagedResult<RepairListItemDto>>("/api/repairs?urgent=true&sort=client", Json);

        Assert.Equal(["Yearly check"], revisions!.Items.Select(r => r.Description));
        Assert.Equal(["Leak"], urgent!.Items.Select(r => r.Description));
    }

    [Fact]
    public async Task Selected_repairs_move_to_a_status_in_one_request_and_an_unseen_one_refuses_them_all()
    {
        var sales = _factory.ClientAs("Sales", TenantId, StoreId.ToString());
        var ids = (await Caller().GetFromJsonAsync<PagedResult<RepairListItemDto>>("/api/repairs", Json))!.Items.Select(r => r.Id).ToList();

        var refused = await sales.PostAsJsonAsync("/api/repairs/status", new ChangeRepairStatusesRequest([.. ids, 987654], RepairStatusCodes.AwaitingPayment));
        var unknown = await sales.PostAsJsonAsync("/api/repairs/status", new ChangeRepairStatusesRequest(ids, "Sideways"));
        var moved = await sales.PostAsJsonAsync("/api/repairs/status", new ChangeRepairStatusesRequest(ids, RepairStatusCodes.AwaitingPayment));

        Assert.Equal(HttpStatusCode.NotFound, refused.StatusCode);
        Assert.Contains("987654", await refused.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        Assert.Equal(new BulkStatusChangeResult(ids.Count, 0), await moved.Content.ReadFromJsonAsync<BulkStatusChangeResult>());
        var after = await Caller().GetFromJsonAsync<PagedResult<RepairListItemDto>>("/api/repairs?status=AwaitingPayment", Json);
        Assert.Equal(ids.Count, after!.Total);
    }

    [Fact]
    public async Task Installations_page_by_days_and_work_order_and_the_calendar_loads_its_window()
    {
        var december = await Caller().GetFromJsonAsync<PagedResult<InstallationListItemDto>>("/api/installations?from=2026-12-01&to=2026-12-10");
        var missingReport = await Caller().GetFromJsonAsync<PagedResult<InstallationListItemDto>>("/api/installations?hasReportPdf=false");
        var calendar = await Caller().GetFromJsonAsync<List<ScheduledInstallationDto>>(
            "/api/installations/calendar?from=2026-12-01T00:00:00&to=2026-12-31T00:00:00");

        Assert.Equal(["2/1"], december!.Items.Select(i => i.QuoteNumber));
        Assert.True(december.Items[0].HasReportPdf);
        Assert.Equal(["3/1"], missingReport!.Items.Select(i => i.QuoteNumber));
        Assert.Equal(["2/1", "3/1"], calendar!.Select(i => i.QuoteNumber));
    }

    [Theory]
    [InlineData("/api/quotes?sort=vat", "Sortable fields: client, createdAt, department, finalPrice, number, status, store.")]
    [InlineData("/api/repairs?sort=description", "Sortable fields: brand, client, insertedAt, status, store, total, type.")]
    [InlineData("/api/repairs?type=Sideways", "'Sideways' is not valid")]
    [InlineData("/api/installations?sort=slot", "Sortable fields: client, date, store.")]
    [InlineData("/api/installations?size=0", "Page size must be between 1 and 100.")]
    [InlineData("/api/installations?from=yesterday", "'yesterday' is not valid")]
    [InlineData("/api/installations/calendar?from=2026-12-01T00:00:00", "'to'")]
    [InlineData("/api/installations/calendar?from=2026-01-01T00:00:00&to=2026-06-01T00:00:00", "at most 93 days")]
    [InlineData("/api/appointments?from=2026-12-01T00:00:00", "'to'")]
    [InlineData("/api/appointments?from=2026-01-01T00:00:00&to=2026-06-01T00:00:00", "at most 93 days")]
    [InlineData("/api/appointments/unscheduled?sort=reference", "Sortable fields: city, client, priority, since.")]
    [InlineData("/api/appointments/unscheduled?type=Block", "'Block' is not a type of appointment")]
    public async Task A_request_outside_the_contract_is_a_400_saying_why(string url, string reason)
    {
        var response = await Caller().GetAsync(url);

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.BadRequest, body);
        Assert.Contains(reason, body);
    }
}
