using Fookbase.Api.Modules.Notifications.DTOs.Requests;
using Fookbase.Api.Modules.Notifications.DTOs.Responses;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Repositories;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Notifications.Services;

public sealed class SystemAnnouncementsService(
    SystemAnnouncementsRepository repository,
    NotificationService notifications,
    TimeProvider timeProvider)
{
    public async Task<SystemAnnouncementPageResponse> ListAsync(
        SystemAnnouncementPageRequest request, CancellationToken cancellationToken)
    {
        var cursor = TimestampCursor.DecodeOrNull(request.Cursor);
        var entries = await repository.ListAsync(cursor, request.Limit + 1, cancellationToken);
        var items = entries.Take(request.Limit).Select(ToResponse).ToArray();
        var nextCursor = entries.Count > request.Limit
            ? new TimestampCursor(items[^1].CreatedAtUtc, items[^1].Id).Encode()
            : null;
        return new(items, nextCursor);
    }

    public async Task<ApplicationResult<SystemAnnouncementResponse>> PublishAsync(
        Guid id, Guid senderId, string? senderUsername, SystemAnnouncementRequest request,
        CancellationToken cancellationToken)
    {
        var title = request.Title.Trim();
        var body = request.Body.Trim();
        var inserted = await repository.InsertWithRecipientsAsync(
            id, senderId, senderUsername, title, body, timeProvider.GetUtcNow(), cancellationToken);
        var announcement = await repository.GetAsync(id, cancellationToken);
        if (announcement.SenderUserId != senderId || announcement.Title != title || announcement.Body != body)
        {
            return ApplicationResult<SystemAnnouncementResponse>.Failure(new(
                "announcement_already_exists", "This announcement ID was already used.", ApplicationErrorType.CONFLICT));
        }

        if (inserted > 0)
        {
            await notifications.PublishAnnouncementAsync(announcement);
        }

        return ApplicationResult<SystemAnnouncementResponse>.Success(ToResponse(announcement));
    }

    private static SystemAnnouncementResponse ToResponse(SystemAnnouncement announcement) =>
        new(announcement.Id, announcement.Title, announcement.Body, announcement.SenderUserId,
            announcement.SenderUsername, announcement.RecipientCount, announcement.CreatedAtUtc);
}
