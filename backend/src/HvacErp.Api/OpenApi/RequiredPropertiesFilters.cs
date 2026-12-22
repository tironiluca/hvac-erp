using System.Reflection;
using System.Text.Json;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace HvacErp.Api.OpenApi;

/// <summary>
/// Marks as required what a caller has to send: a property that is neither nullable nor given a default
/// by its record. <see cref="ResponsePropertiesFilter"/> widens this for what only the API sends.
/// </summary>
internal sealed class RequiredPropertiesFilter : ISchemaFilter
{
    /// <inheritdoc />
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema { Properties.Count: > 0 } concrete)
        {
            return;
        }

        // A record's primary constructor is the one with the most parameters (the other copies it).
        var defaults = context.Type.GetConstructors()
            .OrderByDescending(constructor => constructor.GetParameters().Length)
            .FirstOrDefault()?
            .GetParameters()
            .Where(parameter => parameter.HasDefaultValue)
            .Select(parameter => JsonNamingPolicy.CamelCase.ConvertName(parameter.Name!))
            .ToHashSet() ?? [];

        concrete.Required = concrete.Properties
            .Where(property => !IsNullable(property.Value) && !defaults.Contains(property.Key))
            .Select(property => property.Key)
            .ToHashSet();
    }

    private static bool IsNullable(IOpenApiSchema schema) => schema.Type?.HasFlag(JsonSchemaType.Null) == true;
}

/// <summary>
/// Marks every property of a type that only appears in responses as required: the API writes them all,
/// <c>null</c> included. Types that a request carries keep what <see cref="RequiredPropertiesFilter"/> said.
/// </summary>
internal sealed class ResponsePropertiesFilter : IDocumentFilter
{
    /// <inheritdoc />
    public void Apply(OpenApiDocument document, DocumentFilterContext context)
    {
        var schemas = context.SchemaRepository.Schemas;
        var sent = new HashSet<string>();
        foreach (var operation in document.Paths.Values.SelectMany(path => path.Operations ?? []))
        {
            foreach (var body in operation.Value.RequestBody?.Content?.Values ?? [])
            {
                Collect(body.Schema, schemas, sent);
            }
        }

        foreach (var (name, schema) in schemas)
        {
            if (!sent.Contains(name) && schema is OpenApiSchema { Properties.Count: > 0 } concrete)
            {
                concrete.Required = concrete.Properties.Keys.ToHashSet();
            }
        }
    }

    /// <summary>Adds every named schema reachable from <paramref name="schema"/>.</summary>
    private static void Collect(IOpenApiSchema? schema, IDictionary<string, IOpenApiSchema> schemas, HashSet<string> found)
    {
        if (schema is OpenApiSchemaReference { Reference.Id: { } id })
        {
            if (found.Add(id) && schemas.TryGetValue(id, out var target))
            {
                Collect(target, schemas, found);
            }

            return;
        }

        if (schema is null)
        {
            return;
        }

        IEnumerable<IOpenApiSchema?> parts =
        [
            schema.Items,
            schema.AdditionalProperties,
            .. schema.Properties?.Values ?? [],
            .. schema.AllOf ?? [],
            .. schema.OneOf ?? [],
            .. schema.AnyOf ?? [],
        ];
        foreach (var part in parts)
        {
            Collect(part, schemas, found);
        }
    }
}
