using System.Text;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Pages.Common;

internal static class PagePagination
{
    internal const int DefaultPageSize = 20;
    internal const int MaximumPageSize = 50;

    internal static bool TryPagination(int limit, out ApplicationError? error)
    {
        error = limit is < 1 or > MaximumPageSize
            ? new ApplicationError(ErrorCode.INVALID_PAGINATION, $"Limit must be between 1 and {MaximumPageSize}.", ApplicationErrorType.VALIDATION)
            : null;
        return error is null;
    }

    internal static string EncodeTimelineCursor(DateTimeOffset timestamp, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{timestamp.UtcDateTime.Ticks}:{id:D}"));

    internal static bool TryDecodeTimelineCursor(string? cursor, out DateTimeOffset? timestamp, out Guid? id)
    {
        timestamp = null;
        id = null;
        if (string.IsNullOrWhiteSpace(cursor)) return true;
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split(':');
            if (parts.Length != 2 || !long.TryParse(parts[0], out var ticks) || !Guid.TryParse(parts[1], out var parsedId)) return false;
            timestamp = new DateTimeOffset(new DateTime(ticks, DateTimeKind.Utc));
            id = parsedId;
            return true;
        }
        catch (FormatException) { return false; }
    }

    internal static string EncodeNameCursor(Page page) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Convert.ToBase64String(Encoding.UTF8.GetBytes(page.Name))}:{page.Id:D}"));

    internal static bool TryDecodeNameCursor(string? cursor, out string? name, out Guid? id)
    {
        name = null;
        id = null;
        if (string.IsNullOrWhiteSpace(cursor)) return true;
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split(':');
            if (parts.Length != 2 || !Guid.TryParse(parts[1], out var parsedId)) return false;
            name = Encoding.UTF8.GetString(Convert.FromBase64String(parts[0]));
            id = parsedId;
            return true;
        }
        catch (FormatException) { return false; }
    }

    internal static ApplicationError InvalidCursor() =>
        new("invalid_cursor", "The cursor is invalid.", ApplicationErrorType.VALIDATION);
}
