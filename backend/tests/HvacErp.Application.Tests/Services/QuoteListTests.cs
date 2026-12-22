using HvacErp.Application.Common;
using HvacErp.Application.Dtos;
using HvacErp.Application.Services;
using HvacErp.Application.Tests.Support;
using HvacErp.Domain.Entities;
using HvacErp.Domain.Enums;
using HvacErp.Infrastructure.Persistence;

namespace HvacErp.Application.Tests.Services;

/// <summary>The quote list on the paging contract: default order, sort whitelist, search and filters.</summary>
public class QuoteListTests
{
    private static readonly DateTime Day = new(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

    private readonly AppDbContext _db = TestDb.Create();
    private readonly QuoteService _sut;
    private readonly Client _rossi;
    private readonly Client _bianchi;

    public QuoteListTests()
    {
        _rossi = TestDb.AddClient(_db, "CP0001", "Rossi Impianti");
        _bianchi = TestDb.AddClient(_db, "CP0002", "Bianchi Srl");
        // Lifecycle order, which is not the alphabetical order of the codes.
        _db.QuoteStatuses.AddRange(
            new QuoteStatus { Code = QuoteStatusCodes.Draft, Label = "Draft", SortOrder = 0 },
            new QuoteStatus { Code = QuoteStatusCodes.SurveyDone, Label = "Surveyed", SortOrder = 1 },
            new QuoteStatus { Code = QuoteStatusCodes.Recalled, Label = "Recalled", SortOrder = 2 },
            new QuoteStatus { Code = QuoteStatusCodes.Confirmed, Label = "Confirmed", SortOrder = 3 });
        _db.SaveChanges();
        _sut = new QuoteService(_db, new QuoteNumberingService(_db), new QuotePricingService(_db), new FakeCurrentUser());
    }

    private Quote Add(Client client, int number, int daysAgo, string status = QuoteStatusCodes.Draft,
        string department = QuoteDepartmentCodes.Store, decimal price = 1000m, int version = 1)
    {
        var quote = new Quote
        {
            ClientId = client.Id, Number = number, Version = version, CreatedAt = Day.AddDays(-daysAgo),
            CurrentStatus = status, Department = department, FinalPrice = price,
        };
        _db.Quotes.Add(quote);
        _db.SaveChanges();
        return quote;
    }

    private async Task<List<int>> Numbers(QuoteListQuery query) =>
        (await _sut.ListAsync(query)).Items.Select(q => q.Number).ToList();

    [Fact]
    public async Task Without_a_request_the_newest_come_first_a_page_at_a_time()
    {
        for (var i = 1; i <= 30; i++)
        {
            Add(i % 2 == 0 ? _rossi : _bianchi, number: i, daysAgo: 30 - i);
        }

        var first = await _sut.ListAsync(new QuoteListQuery());
        var second = await _sut.ListAsync(new QuoteListQuery { Page = 2 });

        Assert.Equal((30, 25, 5), (first.Total, first.Items.Count, second.Items.Count));
        Assert.Equal(Enumerable.Range(1, 30).Reverse(), first.Items.Concat(second.Items).Select(q => q.Number));
        var row = first.Items[0];
        Assert.Equal((30, "Rossi Impianti", "CP0001", 1000m), (row.Number, row.ClientName, row.ClientCode, row.FinalPrice));
    }

    [Theory]
    [InlineData("number", "1,2,3,4")]
    [InlineData("number:desc", "4,3,2,1")]
    [InlineData("client", "2,4,1,3")]
    [InlineData("department", "1,3,4,2")]
    [InlineData("status", "3,1,4,2")]
    [InlineData("status:desc", "2,4,1,3")]
    [InlineData("finalPrice", "4,1,3,2")]
    [InlineData("createdAt", "1,2,3,4")]
    [InlineData("createdAt:desc", "4,3,2,1")]
    public async Task Sorts_by_each_allowed_field(string sort, string expected)
    {
        Add(_rossi, 1, daysAgo: 4, QuoteStatusCodes.SurveyDone, QuoteDepartmentCodes.Field, price: 2000m);
        Add(_bianchi, 2, daysAgo: 3, QuoteStatusCodes.Confirmed, QuoteDepartmentCodes.Store, price: 9000m);
        Add(_rossi, 3, daysAgo: 2, QuoteStatusCodes.Draft, QuoteDepartmentCodes.Field, price: 3000m);
        Add(_bianchi, 4, daysAgo: 1, QuoteStatusCodes.Recalled, QuoteDepartmentCodes.Field, price: 500m);

        Assert.Equal(expected, string.Join(",", await Numbers(new QuoteListQuery { Sort = sort })));
    }

    [Fact]
    public async Task A_number_sorts_its_versions_in_the_order_they_were_made()
    {
        Add(_rossi, 7, daysAgo: 5, version: 1);
        Add(_rossi, 3, daysAgo: 4);
        Add(_rossi, 7, daysAgo: 1, version: 2);

        var rows = (await _sut.ListAsync(new QuoteListQuery { Sort = "number" })).Items;

        Assert.Equal(["3/1", "7/1", "7/2"], rows.Select(q => $"{q.Number}/{q.Version}"));
    }

    [Fact]
    public async Task Refuses_a_field_the_list_does_not_sort_by()
    {
        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => _sut.ListAsync(new QuoteListQuery { Sort = "vat" }));

        Assert.Equal("Cannot sort by 'vat'. Sortable fields: client, createdAt, department, finalPrice, number, status, store.", error.Message);
    }

    [Theory]
    [InlineData("rossi", "1,3")]
    [InlineData("CP0002", "2")]
    [InlineData(" 3 ", "3")]
    [InlineData("nobody", "")]
    public async Task Searches_the_client_name_or_code_or_the_quote_number(string search, string expected)
    {
        Add(_rossi, 1, daysAgo: 3);
        Add(_bianchi, 2, daysAgo: 2);
        Add(_rossi, 3, daysAgo: 1);

        Assert.Equal(expected, string.Join(",", await Numbers(new QuoteListQuery { Search = search, Sort = "number" })));
    }

    [Fact]
    public async Task Filters_by_client_status_and_department()
    {
        Add(_rossi, 1, daysAgo: 3, QuoteStatusCodes.Confirmed, QuoteDepartmentCodes.Field);
        Add(_rossi, 2, daysAgo: 2, QuoteStatusCodes.Draft, QuoteDepartmentCodes.Field);
        Add(_bianchi, 3, daysAgo: 1, QuoteStatusCodes.Confirmed, QuoteDepartmentCodes.Store);

        Assert.Equal([2, 1], await Numbers(new QuoteListQuery { ClientId = _rossi.Id }));
        Assert.Equal([3, 1], await Numbers(new QuoteListQuery { Status = QuoteStatusCodes.Confirmed }));
        Assert.Equal([1], await Numbers(new QuoteListQuery { Status = QuoteStatusCodes.Confirmed, Department = QuoteDepartmentCodes.Field }));
        Assert.Equal(0, (await _sut.ListAsync(new QuoteListQuery { ClientId = _bianchi.Id, Status = QuoteStatusCodes.Draft })).Total);
    }
}
