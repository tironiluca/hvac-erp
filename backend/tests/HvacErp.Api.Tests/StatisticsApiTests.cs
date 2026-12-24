using System.Net;
using System.Net.Http.Json;
using HvacErp.Application.Dtos;

namespace HvacErp.Api.Tests;

public class StatisticsApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Requires_a_member_and_valid_dates()
    {
        const string url = "/api/statistics?from=2026-12-01&to=2026-12-31";
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.ClientAs(null).GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientAs(ApiFactory.NoMembership).GetAsync(url)).StatusCode);
        var member = factory.ClientAs("Sales");
        Assert.Equal(HttpStatusCode.BadRequest, (await member.GetAsync("/api/statistics?from=2026-12-01")).StatusCode);
        var result = await member.GetFromJsonAsync<StatisticsDto>(url + "&storeId=987654");
        Assert.NotNull(result);
        Assert.Equal(0, result.IssuedCount);
        Assert.Equal(0, result.PurchaseCount);
        Assert.Single(result.Months);

        const string breakdown = "/api/statistics/breakdown?by=Agent&from=2026-12-01&to=2026-12-31";
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.ClientAs(null).GetAsync(breakdown)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientAs(ApiFactory.NoMembership).GetAsync(breakdown)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync(breakdown)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await member.GetAsync(breakdown.Replace("Agent", "Weather"))).StatusCode);

        const string facts = "/api/statistics/fun-facts?from=2026-12-01&to=2026-12-31";
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.ClientAs(null).GetAsync(facts)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientAs(ApiFactory.NoMembership).GetAsync(facts)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await member.GetAsync("/api/statistics/fun-facts?from=2026-12-01")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync(facts + "&storeId=987654")).StatusCode);

        const string operations = "/api/statistics/operations?from=2026-12-01&to=2026-12-31";
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.ClientAs(null).GetAsync(operations)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientAs(ApiFactory.NoMembership).GetAsync(operations)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await member.GetAsync("/api/statistics/operations?to=2026-12-31")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await member.GetAsync(operations + "&storeId=987654")).StatusCode);
    }
}
