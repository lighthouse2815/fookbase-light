using System.Text;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Pages.Common;

internal static class PagePagination
{
    internal const int DefaultPageSize = 20;
    internal const int MaximumPageSize = 50;

    internal static void ValidateLimit(int limit)
    {
        if (limit is < 1 or > MaximumPageSize)
        {
            throw new BusinessException(ErrorCode.INVALID_PAGINATION with
            {
                Message = $"Số kết quả phải từ 1 đến {MaximumPageSize}."
            });
        }
    }

    internal static string EncodeTimelineCursor(DateTimeOffset timestamp, Guid id) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{timestamp.UtcDateTime.Ticks}:{id:D}"));

    internal static (DateTimeOffset? Timestamp, Guid? Id) DecodeTimelineCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return (null, null);
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split(':');
            if (parts.Length != 2 || !long.TryParse(parts[0], out var ticks) ||
                ticks < DateTime.MinValue.Ticks || ticks > DateTime.MaxValue.Ticks || !Guid.TryParse(parts[1], out var id))
            {
                throw new BusinessException(ErrorCode.INVALID_PAGE_CURSOR);
            }

            return (new DateTimeOffset(ticks, TimeSpan.Zero), id);
        }
        catch (FormatException)
        {
            throw new BusinessException(ErrorCode.INVALID_PAGE_CURSOR);
        }
    }

    internal static string EncodeNameCursor(Page page) =>
        Convert.ToBase64String(Encoding.UTF8.GetBytes($"{Convert.ToBase64String(Encoding.UTF8.GetBytes(page.Name))}:{page.Id:D}"));

    internal static (string? Name, Guid? Id) DecodeNameCursor(string? cursor)
    {
        if (string.IsNullOrWhiteSpace(cursor)) return (null, null);
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(cursor)).Split(':');
            if (parts.Length != 2 || !Guid.TryParse(parts[1], out var id))
            {
                throw new BusinessException(ErrorCode.INVALID_PAGE_CURSOR);
            }

            return (Encoding.UTF8.GetString(Convert.FromBase64String(parts[0])), id);
        }
        catch (FormatException)
        {
            throw new BusinessException(ErrorCode.INVALID_PAGE_CURSOR);
        }
    }
}
