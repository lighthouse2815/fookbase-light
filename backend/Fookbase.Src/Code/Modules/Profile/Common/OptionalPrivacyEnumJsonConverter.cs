using System.Text.Json;
using System.Text.Json.Serialization;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Profile.Common;

public sealed class OptionalPrivacyEnumJsonConverter<TEnum> : JsonConverter<TEnum?> where TEnum : struct, Enum
{
    // Privacy enums use nonnegative int values. An unknown name is rejected by EnumDataType with the field's message.
    private static readonly TEnum InvalidValue = (TEnum)Enum.ToObject(typeof(TEnum), -1);

    public override TEnum? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Null => null,
            _ => throw new JsonException("Expected a privacy setting name.")
        };
        return EnumText.TryParseOptional(text, out TEnum? value) ? value : InvalidValue;
    }

    public override void Write(Utf8JsonWriter writer, TEnum? value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value?.ToApiName());
}
