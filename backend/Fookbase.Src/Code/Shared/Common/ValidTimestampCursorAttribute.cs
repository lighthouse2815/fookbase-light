using System.ComponentModel.DataAnnotations;

namespace Fookbase.Api.Shared.Common;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class ValidTimestampCursorAttribute : ValidationAttribute
{
    public override bool IsValid(object? value)
    {
        if (value is null) return true;
        if (value is not string text) return false;

        try
        {
            _ = TimestampCursor.DecodeOrNull(text);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
