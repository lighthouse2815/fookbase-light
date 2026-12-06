using System.Text.RegularExpressions;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Pages.Common;

public static partial class PageNormalization
{
    public static string NormalizeName(string? value)
    {
        var normalized = TextNormalization.NormalizeOptionalText(value) ?? string.Empty;
        if (normalized.Length is < 1 or > 120)
        {
            throw new ArgumentException("Tên trang phải có từ 1 đến 120 ký tự.");
        }

        return normalized;
    }

    public static string NormalizeUsername(string? username)
    {
        var normalized = TextNormalization.NormalizeOptionalText(username)?.ToLowerInvariant() ?? string.Empty;
        if (normalized.Length is < 3 or > 50 ||
            !UsernamePattern().IsMatch(normalized))
        {
            throw new ArgumentException("Tên người dùng của trang phải có từ 3 đến 50 ký tự, chỉ gồm chữ cái thường không dấu, chữ số, dấu chấm hoặc dấu gạch dưới.");
        }

        return normalized;
    }

    public static string NormalizeCategory(string? value)
    {
        var normalized = TextNormalization.NormalizeOptionalText(value) ?? string.Empty;
        if (normalized.Length is < 1 or > 80)
        {
            throw new ArgumentException("Danh mục trang phải có từ 1 đến 80 ký tự.");
        }

        return normalized;
    }

    public static string? NormalizeBio(string? value)
    {
        var normalized = TextNormalization.NormalizeOptionalText(value);
        if (normalized?.Length > 2_000)
        {
            throw new ArgumentException("Giới thiệu trang không được vượt quá 2.000 ký tự.");
        }

        return normalized;
    }

    [GeneratedRegex("^[a-z0-9._]+$", RegexOptions.CultureInvariant)]
    private static partial Regex UsernamePattern();
}
