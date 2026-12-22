using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>The repair list on the paging contract: totals in SQL, default order, sort whitelist, search and filters.</summary>
public class RepairListTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

    private readonly AppDbContext _db = TestDb.Create();
    private readonly RepairService _sut;
    private readonly Client _rossi;
    private readonly Client _bianchi;
    private readonly ServiceItem _labour;

    public RepairListTests()
    {
        _rossi = TestDb.AddClient(_db, "CP0001", "Rossi Impianti");
        _bianchi = TestDb.AddClient(_db, "CP0002", "Bianchi Srl");
        _labour = new ServiceItem { Name = "Labour" };
        _db.ServiceItems.Add(_labour);
        _db.RepairStatuses.AddRange(
            new RepairStatus { Code = RepairStatusCodes.New, Label = "New", SortOrder = 0 },
            new RepairStatus { Code = RepairStatusCodes.InProgress, Label = "In progress", SortOrder = 3 },
            new RepairStatus { Code = RepairStatusCodes.Closed, Label = "Closed", SortOrder = 7 });
        _db.SaveChanges();
        _sut = new RepairService(_db, new FakeCurrentUser());
    }

    private Repair Add(Client client, int daysAgo, string status = RepairStatusCodes.New, RepairType type = RepairType.Repair,
        string? brand = null, string description = "Not cooling", bool urgent = false, decimal rounding = 0m, params decimal[] lines)
    {
        var repair = new Repair
        {
            ClientId = client.Id, InsertedAt = Day.AddDays(-daysAgo), Status = status, Type = type, Brand = brand,
            Description = description, Urgent = urgent, Rounding = rounding,
        };
        foreach (var amount in lines)
        {
            repair.ServiceItems.Add(new RepairServiceItem { ServiceItemId = _labour.Id, Quantity = 2, UnitPrice = amount / 2 });
        }
        _db.Repairs.Add(repair);
        _db.SaveChanges();
        return repair;
    }

    private async Task<string> Ids(RepairListQuery query, params Repair[] order)
    {
        var ids = (await _sut.ListAsync(query)).Items.Select(r => r.Id).ToList();
        return string.Join(",", ids.Select(id => Array.FindIndex(order, r => r.Id == id) + 1));
    }

    [Fact]
    public async Task Pages_newest_first_with_the_total_of_the_lines_and_rounding()
    {
        var old = Add(_rossi, daysAgo: 9, lines: [100m, 50m]);
        var recent = Add(_bianchi, daysAgo: 1, rounding: -0.5m, lines: [80m]);
        Add(_rossi, daysAgo: 5);

        var page = await _sut.ListAsync(new RepairListQuery { Size = 2 });

        Assert.Equal((3, 2), (page.Total, page.Items.Count));
        Assert.Equal([recent.Id, page.Items[1].Id], page.Items.Select(r => r.Id));
        Assert.Equal((79.5m, "Bianchi Srl"), (page.Items[0].Total, page.Items[0].ClientName));
        var last = Assert.Single((await _sut.ListAsync(new RepairListQuery { Size = 2, Page = 2 })).Items);
        Assert.Equal((old.Id, 150m), (last.Id, last.Total));
    }

    [Theory]
    [InlineData("insertedAt", "1,2,3,4")]
    [InlineData("type", "1,2,4,3")]
    [InlineData("client", "2,4,1,3")]
    [InlineData("brand", "3,1,2,4")]
    [InlineData("brand:desc", "2,1,3,4")]
    [InlineData("status", "4,2,1,3")]
    [InlineData("total", "4,3,1,2")]
    [InlineData("total:desc", "2,1,3,4")]
    public async Task Sorts_by_each_allowed_field(string sort, string expected)
    {
        var one = Add(_rossi, 4, RepairStatusCodes.Closed, RepairType.Repair, "Daikin", lines: [300m]);
        var two = Add(_bianchi, 3, RepairStatusCodes.InProgress, RepairType.Repair, "Mitsubishi", lines: [500m]);
        var three = Add(_rossi, 2, RepairStatusCodes.Closed, RepairType.Revision, "Ariston", lines: [100m]);
        var four = Add(_bianchi, 1, RepairStatusCodes.New, RepairType.Repair, brand: null);

        Assert.Equal(expected, await Ids(new RepairListQuery { Sort = sort }, one, two, three, four));
    }

    [Theory]
    [InlineData("daikin", "1")]
    [InlineData("leaking", "2")]
    [InlineData("bianchi", "2")]
    [InlineData("CP0001", "1,3")]
    public async Task Searches_client_brand_and_description(string search, string expected)
    {
        var one = Add(_rossi, 3, brand: "Daikin");
        var two = Add(_bianchi, 2, description: "Water leaking");
        var three = Add(_rossi, 1);

        Assert.Equal(expected, await Ids(new RepairListQuery { Search = search, Sort = "insertedAt" }, one, two, three));
    }

    [Fact]
    public async Task Searches_the_repair_id_when_the_term_is_a_number()
    {
        Add(_rossi, 2);
        var wanted = Add(_rossi, 1);

        var found = Assert.Single((await _sut.ListAsync(new RepairListQuery { Search = wanted.Id.ToString() })).Items);

        Assert.Equal(wanted.Id, found.Id);
    }

    [Fact]
    public async Task Filters_by_client_status_type_and_urgency()
    {
        var one = Add(_rossi, 4, RepairStatusCodes.New, RepairType.Repair, urgent: true);
        var two = Add(_rossi, 3, RepairStatusCodes.Closed, RepairType.Revision);
        var three = Add(_bianchi, 2, RepairStatusCodes.New, RepairType.Revision, urgent: true);

        Assert.Equal("1,2", await Ids(new RepairListQuery { ClientId = _rossi.Id, Sort = "insertedAt" }, one, two, three));
        Assert.Equal("1,3", await Ids(new RepairListQuery { Status = RepairStatusCodes.New, Sort = "insertedAt" }, one, two, three));
        Assert.Equal("2,3", await Ids(new RepairListQuery { Type = RepairType.Revision, Sort = "insertedAt" }, one, two, three));
        Assert.Equal("1,3", await Ids(new RepairListQuery { Urgent = true, Sort = "insertedAt" }, one, two, three));
        Assert.Equal("2", await Ids(new RepairListQuery { Urgent = false }, one, two, three));
    }

    [Fact]
    public async Task Refuses_a_field_the_list_does_not_sort_by()
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ListAsync(new RepairListQuery { Sort = "description" }));

        Assert.Equal("Cannot sort by 'description'. Sortable fields: brand, client, insertedAt, status, store, total, type.", error.Message);
    }
}
