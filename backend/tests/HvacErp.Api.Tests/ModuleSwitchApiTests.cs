using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using HvacErp.Application.Dtos;

namespace HvacErp.Api.Tests;

/// <summary>An API host that switches the ERP and F-Gas modules off (<c>Modules:Disabled</c>).</summary>
public sealed class ModulesOffApiFactory : ApiFactory
{
    protected override IEnumerable<(string Key, string Value)> ExtraSettings => [("Modules:Disabled", "Erp, FGas")];
}

public class ModuleSwitchApiTests(ModulesOffApiFactory factory) : IClassFixture<ModulesOffApiFactory>
{
    [Theory]
    [InlineData("GET", "/api/admin/erp-connection", "Erp")]
    [InlineData("PUT", "/api/admin/erp-connection", "Erp")]
    [InlineData("POST", "/api/admin/erp-connection/test", "Erp")]
    [InlineData("GET", "/api/erp-exports", "Erp")]
    [InlineData("POST", "/api/erp-exports/retry", "Erp")]
    [InlineData("GET", "/api/quotes/1/erp-export", "Erp")]
    [InlineData("POST", "/api/quotes/1/erp-export", "Erp")]
    [InlineData("POST", "/api/quotes/1/erp-export/status", "Erp")]
    [InlineData("GET", "/api/fgas-records?quoteId=1", "FGas")]
    [InlineData("GET", "/api/fgas-records/register", "FGas")]
    [InlineData("GET", "/api/fgas-records/register/totals", "FGas")]
    [InlineData("POST", "/api/fgas-records", "FGas")]
    [InlineData("POST", "/api/fgas-records/1/void", "FGas")]
    public async Task A_switched_off_module_answers_404_naming_it(string method, string url, string module)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), url);
        if (method is "POST" or "PUT")
        {
            request.Content = JsonContent.Create(new { });
        }

        var response = await factory.ClientAs("Admin").SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(module, problem.GetProperty("module").GetString());
        Assert.Equal("Module switched off", problem.GetProperty("title").GetString());
    }

    [Fact]
    public async Task Authentication_and_role_still_come_first()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await factory.ClientAs(null).GetAsync("/api/erp-exports")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await factory.ClientAs("Sales").GetAsync("/api/erp-exports")).StatusCode);
    }

    [Fact]
    public async Task The_core_stays_on_and_the_profile_lists_no_switched_off_module()
    {
        var client = factory.ClientAs("Sales");

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/quotes")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/dashboard")).StatusCode);
        var me = await client.GetFromJsonAsync<CurrentUserDto>("/api/me");
        Assert.Empty(me!.Modules);
    }
}

public class ModuleDefaultsApiTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task Every_module_is_on_without_configuration()
    {
        var me = await factory.ClientAs("Sales").GetFromJsonAsync<CurrentUserDto>("/api/me");

        Assert.Equal(["Erp", "FGas"], me!.Modules);
        Assert.Equal(HttpStatusCode.OK, (await factory.ClientAs("Sales").GetAsync("/api/fgas-records?quoteId=1")).StatusCode);
    }
}
