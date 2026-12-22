using System.Text.Json;
using HvacErp.Api.OpenApi;

namespace HvacErp.Api.Tests;

/// <summary>The committed OpenAPI document is the API's own, and says what its types say about null.</summary>
public class ApiDocumentTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Fact]
    public async Task CommittedDocument_IsTheApis()
    {
        var committed = await File.ReadAllTextAsync(Path.Combine(BackendDirectory(), "openapi.json"));

        var current = await ApiDocument.RenderAsync(factory.Services);

        Assert.True(
            committed.ReplaceLineEndings("\n") == current,
            "backend/openapi.json is out of date. From backend/src/HvacErp.Api run `dotnet run -- openapi ../../openapi.json`, "
            + $"then `npm run generate:api` in frontend/. First difference: {FirstDifference(committed.ReplaceLineEndings("\n"), current)}");
    }

    [Fact]
    public async Task Response_AlwaysCarriesEveryProperty_NullIncluded()
    {
        var client = await SchemaAsync("ClientDto");

        Assert.Equal(Names(client.GetProperty("properties")), Required(client));
        Assert.True(client.GetProperty("properties").GetProperty("city").GetProperty("nullable").GetBoolean());
        Assert.False(client.GetProperty("properties").GetProperty("fullName").TryGetProperty("nullable", out _));
    }

    [Fact]
    public async Task Request_RequiresOnlyWhatIsNeitherNullableNorGivenADefault()
    {
        var store = await SchemaAsync("UpsertStoreRequest");
        Assert.Equal(["name"], Required(store));

        // Also sent as part of a request, so what may be left out stays optional in the response too.
        var section = await SchemaAsync("PdfSection");
        Assert.Contains("columns", Required(section));
        Assert.DoesNotContain("titleOverride", Required(section));
    }

    [Fact]
    public async Task ListQuery_DoesNotOfferTheTrimmedSearchTerm()
    {
        using var document = JsonDocument.Parse(await ApiDocument.RenderAsync(factory.Services));
        var parameters = document.RootElement.GetProperty("paths").GetProperty("/api/clients").GetProperty("get")
            .GetProperty("parameters").EnumerateArray().Select(parameter => parameter.GetProperty("name").GetString());

        Assert.Equal(["sourceId", "city", "page", "size", "sort", "search"], parameters);
    }

    private async Task<JsonElement> SchemaAsync(string name)
    {
        using var document = JsonDocument.Parse(await ApiDocument.RenderAsync(factory.Services));
        return document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(name).Clone();
    }

    private static List<string> Names(JsonElement properties) => properties.EnumerateObject().Select(property => property.Name).ToList();

    private static List<string> Required(JsonElement schema) =>
        schema.GetProperty("required").EnumerateArray().Select(name => name.GetString()!).ToList();

    private static string FirstDifference(string committed, string current)
    {
        var pairs = committed.Split('\n').Zip(current.Split('\n'));
        var line = pairs.TakeWhile(pair => pair.First == pair.Second).Count();
        return $"line {line + 1}: `{current.Split('\n').ElementAtOrDefault(line)?.Trim()}`";
    }

    private static string BackendDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "HvacErp.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("HvacErp.sln not found above the test output.");
    }
}
