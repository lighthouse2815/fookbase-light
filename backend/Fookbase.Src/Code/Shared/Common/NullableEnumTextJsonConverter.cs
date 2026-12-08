using System.Text.Json;
using System.Text.Json.Serialization;

namespace Fookbase.Api.Shared.Common;

public sealed class NullableEnumTextJsonConverter<TEnum> : JsonConverter<TEnum?> where TEnum : struct, Enum
{
    // The request enums using this converter reserve -1 for invalid input so EnumDataType can report the field error.
    private static readonly TEnum InvalidValue = (TEnum)Enum.ToObject(typeof(TEnum), -1);

    public override TEnum? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString(),
            JsonTokenType.Null => null,
            _ => throw new JsonException("Expected an enum name.")
        };
        return EnumText.TryParseOptional(text, out TEnum? value) ? value : InvalidValue;
    }

    public override void Write(Utf8JsonWriter writer, TEnum? value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value?.ToApiName());
}
