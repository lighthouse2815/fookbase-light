using Fookbase.Api.Modules.Notifications.DTOs.Requests;
using Fookbase.Api.Modules.Notifications.DTOs.Responses;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Notifications.Services;

public sealed class SystemAnnouncementsService(
    SystemAnnouncementsRepository systemAnnouncementsRepository,
    NotificationService notificationService)
{
    public async Task<SystemAnnouncementPageResponse> ListAsync(
        SystemAnnouncementPageRequest request, CancellationToken cancellationToken)
    {
        var cursor = TimestampCursor.DecodeOrNull(request.Cursor);
        var entries = await systemAnnouncementsRepository.ListAsync(cursor, request.Limit + 1, cancellationToken);
        var items = entries.Take(request.Limit).Select(ToResponse).ToArray();
        var nextCursor = entries.Count > request.Limit
            ? new TimestampCursor(items[^1].CreatedAtUtc, items[^1].Id).Encode()
            : null;
        return new(items, nextCursor);
    }

    public async Task<SystemAnnouncementResponse> PublishAsync(
        Guid id, Guid senderId, string? senderUsername, SystemAnnouncementRequest request,
        CancellationToken cancellationToken)
    {
        if (id == Guid.Empty)
        {
            throw new BusinessException(ErrorCode.INVALID_REQUEST with { Message = "Mã thông báo là bắt buộc." });
        }

        var title = request.Title.Trim();
        var body = request.Body.Trim();
        var inserted = await systemAnnouncementsRepository.InsertWithRecipientsAsync(
            id, senderId, senderUsername, title, body, DateTimeOffset.UtcNow, cancellationToken);
        var announcement = await systemAnnouncementsRepository.GetAsync(id, cancellationToken);
        if (announcement.SenderUserId != senderId || announcement.Title != title || announcement.Body != body)
        {
            throw new BusinessException(ErrorCode.ANNOUNCEMENT_ALREADY_EXISTS);
        }

        if (inserted > 0)
        {
            await notificationService.PublishAnnouncementAsync(announcement);
        }

        return ToResponse(announcement);
    }

    private static SystemAnnouncementResponse ToResponse(SystemAnnouncement announcement) =>
        new(announcement.Id, announcement.Title, announcement.Body, announcement.SenderUserId,
            announcement.SenderUsername, announcement.RecipientCount, announcement.CreatedAtUtc);
}
