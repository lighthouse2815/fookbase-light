using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Events.Common;

public static class EventNormalization
{
    public static string NormalizeName(string? eventName)
    {
        var normalizedName = TextNormalization.NormalizeOptionalText(eventName) ?? string.Empty;
        if (normalizedName.Length is < 1 or > 160)
            throw new ArgumentException("Tên sự kiện phải có từ 1 đến 160 ký tự.");
        return normalizedName;
    }

    public static string? NormalizeDescription(string? eventDescription)
    {
        var normalizedDescription = TextNormalization.NormalizeOptionalText(eventDescription);
        if (normalizedDescription?.Length > 10_000)
            throw new ArgumentException("Mô tả sự kiện không được vượt quá 10000 ký tự.");
        return normalizedDescription;
    }

    public static DateTimeOffset? NormalizeEnd(
        DateTimeOffset? endsAtUtc,
        DateTimeOffset startsAtUtc)
    {
        if (endsAtUtc is null)
            return null;
        var normalizedEndsAtUtc = endsAtUtc.Value.ToUniversalTime();
        if (normalizedEndsAtUtc <= startsAtUtc)
            throw new ArgumentException("Thời gian kết thúc phải sau thời gian bắt đầu.");
        return normalizedEndsAtUtc;
    }
}
