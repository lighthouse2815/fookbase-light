using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Shared.Common;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class OptionalEnumValueAttribute<TEnum> : ValidationAttribute where TEnum : struct, Enum
{
    public override bool IsValid(object? value) =>
        value is null ||
        value is string text && EnumText.TryParseOptional<TEnum>(text, out _);
}
