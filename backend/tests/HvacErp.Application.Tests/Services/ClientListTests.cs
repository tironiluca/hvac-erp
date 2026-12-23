using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>The client list on the paging contract: pages, totals, the sort whitelist, search and filters.</summary>
public class ClientListTests
{
    private readonly AppDbContext _db = TestDb.Create();
    private readonly ClientService _sut;

    public ClientListTests() => _sut = new ClientService(_db, new FakeCurrentUser());

    private Client Add(string code, string name, string? city = null, string? phone = null, string? mobile = null, ClientSource? source = null)
    {
        var client = new Client { Code = code, FullName = name, City = city, Phone = phone, Mobile = mobile, Source = source };
        _db.Clients.Add(client);
        _db.SaveChanges();
        return client;
    }

    private Task<PagedResult<ClientDto>> List(ClientListQuery query) => _sut.ListAsync(query);

    [Fact]
    public async Task Pages_through_every_client_past_the_old_100_row_cap()
    {
        for (var i = 1; i <= 130; i++)
        {
            _db.Clients.Add(new Client { Code = $"C{i:D3}", FullName = $"Client {i:D3}" });
        }
        _db.SaveChanges();

        var pages = new List<PagedResult<ClientDto>>();
        for (var page = 1; page <= 3; page++)
        {
            pages.Add(await List(new ClientListQuery { Page = page, Size = 50 }));
        }

        Assert.All(pages, p => Assert.Equal(130, p.Total));
        Assert.Equal([50, 50, 30], pages.Select(p => p.Items.Count));
        var names = pages.SelectMany(p => p.Items).Select(c => c.FullName).ToList();
        Assert.Equal(Enumerable.Range(1, 130).Select(i => $"Client {i:D3}"), names);

        var pastTheEnd = await List(new ClientListQuery { Page = 4, Size = 50 });
        Assert.Empty(pastTheEnd.Items);
        Assert.Equal((130, 4, 50), (pastTheEnd.Total, pastTheEnd.Page, pastTheEnd.Size));
    }

    [Fact]
    public async Task Without_a_request_the_first_25_come_by_name_and_equal_names_by_id()
    {
        var third = Add("C3", "Rossi");
        var first = Add("C1", "Rossi");
        Add("C0", "Bianchi");
        var second = Add("C2", "Rossi");

        var result = await List(new ClientListQuery());

        Assert.Equal((1, PageRequest.DefaultSize, 4), (result.Page, result.Size, result.Total));
        Assert.Equal(["C0", third.Code, first.Code, second.Code], result.Items.Select(c => c.Code));
    }

    [Theory]
    [InlineData("code", "A1,B2,C3")]
    [InlineData("code:desc", "C3,B2,A1")]
    [InlineData("CITY:asc", "B2,C3,A1")]
    [InlineData("city:desc", "A1,C3,B2")]
    [InlineData("fullName", "C3,A1,B2")]
    [InlineData("source", "A1,B2,C3")]
    [InlineData(" source : DESC ", "B2,A1,C3")]
    public async Task Sorts_by_each_allowed_field_either_way(string sort, string expectedCodes)
    {
        var shop = new ClientSource { Description = "Shop" };
        var web = new ClientSource { Description = "Web" };
        Add("A1", "Bruno", city: "Torino", source: shop);
        Add("B2", "Carla", city: "Bergamo", source: web);
        Add("C3", "Anna", city: "Milano");

        var result = await List(new ClientListQuery { Sort = sort });

        Assert.Equal(expectedCodes.Split(','), result.Items.Select(c => c.Code));
    }

    [Theory]
    [InlineData("city")]
    [InlineData("city:desc")]
    [InlineData("source")]
    [InlineData("source:desc")]
    public async Task Clients_without_the_value_come_last_either_way(string sort)
    {
        Add("A0", "Without", city: null);
        Add("B1", "Anna", city: "Bergamo", source: new ClientSource { Description = "Shop" });
        Add("C2", "Bruno", city: "Torino", source: new ClientSource { Description = "Web" });

        var result = await List(new ClientListQuery { Sort = sort });

        Assert.Equal("A0", result.Items[^1].Code);
    }

    [Theory]
    [InlineData("taxCode", "Cannot sort by 'taxCode'. Sortable fields: city, code, fullName, source.")]
    [InlineData("fullName:up", "Sort direction must be 'asc' or 'desc', not 'up'.")]
    public async Task An_unknown_sort_field_or_direction_is_refused(string sort, string message)
    {
        var refused = await Assert.ThrowsAsync<BusinessRuleException>(() => List(new ClientListQuery { Sort = sort }));
        Assert.Equal(message, refused.Message);
    }

    [Theory]
    [InlineData(0, 25)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    [InlineData(PageRequest.MaxPage + 1, 25)]
    public async Task A_page_or_size_out_of_range_is_refused(int page, int size)
    {
        await Assert.ThrowsAsync<BusinessRuleException>(() => List(new ClientListQuery { Page = page, Size = size }));
    }

    [Theory]
    [InlineData("ROSSI", "A1")]
    [InlineData("b2", "B2")]
    [InlineData("02 555", "A1")]
    [InlineData("333 12", "B2")]
    [InlineData("  ", "A1,B2")]
    public async Task Search_matches_name_code_phone_or_mobile_ignoring_case(string search, string expectedCodes)
    {
        Add("A1", "Mario Rossi", phone: "02 5550100");
        Add("B2", "Giulia Verdi", mobile: "333 1234567");

        var result = await List(new ClientListQuery { Search = search, Sort = "code" });

        Assert.Equal(expectedCodes.Split(','), result.Items.Select(c => c.Code));
        Assert.Equal(result.Items.Count, result.Total);
    }

    [Fact]
    public async Task Filters_by_source_and_by_whole_city_name()
    {
        var shop = new ClientSource { Description = "Shop" };
        Add("A1", "Anna", city: "Milano", source: shop);
        Add("B2", "Bruno", city: "Milano");
        Add("C3", "Carla", city: "Milano Marittima", source: shop);

        var fromShop = await List(new ClientListQuery { SourceId = shop.Id, Sort = "code" });
        var inMilan = await List(new ClientListQuery { City = " milano ", Sort = "code" });
        var both = await List(new ClientListQuery { SourceId = shop.Id, City = "MILANO" });

        Assert.Equal(["A1", "C3"], fromShop.Items.Select(c => c.Code));
        Assert.Equal(["A1", "B2"], inMilan.Items.Select(c => c.Code));
        Assert.Equal(["A1"], both.Items.Select(c => c.Code));
        Assert.Equal("Shop", both.Items[0].SourceDescription);
        Assert.Null(inMilan.Items[1].SourceDescription);
    }
}
