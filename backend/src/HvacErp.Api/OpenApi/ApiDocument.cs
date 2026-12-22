using System.Globalization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.Swagger;

namespace HvacErp.Api.OpenApi;

/// <summary>
/// The API's OpenAPI document. Swagger UI serves it in Development; <c>dotnet run -- openapi &lt;file&gt;</c>
/// writes it to <c>backend/openapi.json</c>, which the SPA's types and the published reference are made from.
/// </summary>
public static class ApiDocument
{
    private const string Name = "v1";

    /// <summary>What the start-up insists on, for a run that only writes the document and connects to nothing.</summary>
    public static IReadOnlyDictionary<string, string?> PlaceholderSettings { get; } = new Dictionary<string, string?>
    {
        ["ConnectionStrings:Postgres"] = "Host=unused",
        ["Supabase:Url"] = "https://unused.invalid",
        ["Supabase:ServiceRoleKey"] = "unused",
    };

    /// <summary>Registers the document: its texts from the XML docs, its nullability from the C# types.</summary>
    public static IServiceCollection AddApiDocument(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(options =>
        {
            // Surface the <summary> docs of every layer (controllers + DTOs + domain codes).
            foreach (var xml in Directory.EnumerateFiles(AppContext.BaseDirectory, "HvacErp.*.xml").Order(StringComparer.Ordinal))
            {
                options.IncludeXmlComments(xml, includeControllerXmlComments: true);
            }

            // What the C# types say about null reaches the document, and from there the SPA's types.
            options.SupportNonNullableReferenceTypes();
            options.UseAllOfToExtendReferenceSchemas();
            options.SchemaFilter<RequiredPropertiesFilter>();
            options.DocumentFilter<ResponsePropertiesFilter>();
            // `clientId`, as callers write it; ASP.NET Core reads query names in any case.
            options.DescribeAllParametersInCamelCase();
        });
        return services;
    }

    /// <summary>The document as indented JSON with <c>\n</c> line ends, the same on every machine.</summary>
    public static async Task<string> RenderAsync(IServiceProvider services)
    {
        using var scope = services.CreateScope();
        var document = await scope.ServiceProvider.GetRequiredService<IAsyncSwaggerProvider>().GetSwaggerAsync(Name);
        await using var text = new StringWriter(CultureInfo.InvariantCulture);
        document.SerializeAsV3(new OpenApiJsonWriter(text));
        return text.ToString().ReplaceLineEndings("\n") + "\n";
    }
}
