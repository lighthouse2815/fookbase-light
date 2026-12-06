using System.Text;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Photos.Common;

internal static class PhotoPagination
{
    internal static void ValidateLimit(int limit)
    {
        if (limit is < 1 or > 100)
        {
            throw new BusinessException(ErrorCode.INVALID_ALBUM_PAGE_LIMIT);
        }
    }

    internal static string Encode(DateTimeOffset cursorTimestamp, Guid cursorId) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{cursorTimestamp.UtcTicks}|{cursorId}"));

    internal static bool TryDecode(string? encodedCursor, out DateTimeOffset cursorTimestamp, out Guid cursorId)
    {
        cursorTimestamp = default;
        cursorId = default;
        try
        {
            var cursorParts = Encoding.UTF8.GetString(Convert.FromBase64String(encodedCursor ?? string.Empty)).Split('|');
            if (cursorParts.Length != 2 || !long.TryParse(cursorParts[0], out var utcTicks) || !Guid.TryParse(cursorParts[1], out cursorId)) return false;
            cursorTimestamp = new DateTimeOffset(utcTicks, TimeSpan.Zero);
            return true;
        }
        catch (FormatException) { return false; }
        catch (ArgumentException) { return false; }
    }
}
