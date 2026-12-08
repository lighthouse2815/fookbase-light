using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Fookbase.Api.Shared.Common;

public sealed class EnumTextRequestSchemaFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (schema is not OpenApiSchema { Properties: { Count: > 0 } properties })
        {
            return;
        }

        foreach (var property in context.Type.GetProperties())
        {
            var converter = property.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType;
            var jsonName = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            if (converter is { IsConstructedGenericType: true } &&
                converter.GetGenericTypeDefinition() == typeof(NullableEnumTextJsonConverter<>) &&
                properties.ContainsKey(jsonName))
            {
                properties[jsonName] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
            }
        }
    }
}
