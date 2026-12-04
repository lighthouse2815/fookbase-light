using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;

namespace Fookbase.Api.Modules.Profile.Common;

public sealed class PrivacySettingsRequestSchemaFilter : ISchemaFilter
{
    public void Apply(IOpenApiSchema schema, SchemaFilterContext context)
    {
        if (context.Type != typeof(UpdatePrivacySettingsRequest) || schema is not OpenApiSchema { Properties: { } properties })
        {
            return;
        }

        foreach (var property in context.Type.GetProperties())
        {
            var converter = property.GetCustomAttribute<JsonConverterAttribute>()?.ConverterType;
            var jsonName = JsonNamingPolicy.CamelCase.ConvertName(property.Name);
            if (converter is { IsConstructedGenericType: true } &&
                converter.GetGenericTypeDefinition() == typeof(OptionalPrivacyEnumJsonConverter<>) &&
                properties.ContainsKey(jsonName))
            {
                properties[jsonName] = new OpenApiSchema { Type = JsonSchemaType.String | JsonSchemaType.Null };
            }
        }
    }
}
