using Fookbase.Api.Modules.Notifications.Mappers;
using Fookbase.Api.Modules.Notifications.Repositories;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Notifications.Common;
using Fookbase.Api.Modules.Notifications.DTOs.Requests;
using Fookbase.Api.Modules.Notifications.DTOs.Responses;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Notifications.Services;

public sealed class NotificationService(
    NotificationsRepository repository,
    UserProfileRepository userProfiles,
    SystemAnnouncementsRepository announcementsRepository,
    NotificationVisibilityService visibility,
    FookbaseUnitOfWork unitOfWork,
    IHubContext<NotificationsHub> hubContext,
    TimeProvider timeProvider,
    ILogger<NotificationService> logger)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 100;
    private const int MaximumRealtimeConcurrency = 16;

    // Use for operations whose pending changes are committed by one SaveChangesAsync call.
    internal async Task SaveAndSendAsync(
        Guid recipientUserId,
        Guid? actorUserId,
        NotificationType type,
        NotificationEntityType? entityType,
        Guid? entityId,
        CancellationToken cancellationToken = default)
    {
        var notification = await QueueAsync(
            recipientUserId, actorUserId, type, entityType, entityId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        if (notification is not null)
        {
            await PublishAsync(notification, cancellationToken);
        }
    }

    internal async Task SaveAndSendEventAsync(
        IReadOnlyCollection<Guid> recipientUserIds,
        Guid actorUserId,
        NotificationType type,
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        var recipientIds = recipientUserIds.Where(userId => userId != actorUserId).Distinct().ToArray();
        var unreadByRecipient = recipientIds.Length == 0
            ? []
            : await repository.LoadUnreadEventNotificationsForUpdateAsync(
                recipientIds, actorUserId, type, eventId, cancellationToken);
        var notifications = new List<Notification>(recipientIds.Length);
        var newNotifications = new List<Notification>();
        var now = timeProvider.GetUtcNow();

        foreach (var recipientId in recipientIds)
        {
            if (unreadByRecipient.TryGetValue(recipientId, out var notification))
            {
                notification.Refresh(now);
            }
            else
            {
                notification = new Notification(
                    Guid.NewGuid(), recipientId, actorUserId, type, NotificationEntityType.EVENT, eventId, now);
                newNotifications.Add(notification);
            }

            notifications.Add(notification);
        }

        if (newNotifications.Count > 0)
            await repository.InsertManyAsync(newNotifications, autoSave: false, cancellationToken: cancellationToken);

        // Save pending event changes even when there are no recipients.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await PublishEventNotificationsAsync(notifications, cancellationToken);
    }

    public async Task<Notification?> QueueAsync(
        Guid recipientUserId,
        Guid? actorUserId,
        NotificationType type,
        NotificationEntityType? entityType,
        Guid? entityId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == recipientUserId)
        {
            return null;
        }

        var now = timeProvider.GetUtcNow();
        if (actorUserId is not null && entityType is not null && entityId is not null)
        {
            var unread = await repository.FindUnreadForUpdateAsync(recipientUserId, actorUserId, type, entityType, entityId, cancellationToken);
            if (unread is not null)
            {
                unread.Refresh(now);
                return unread;
            }
        }

        var notification = new Notification(
            Guid.NewGuid(),
            recipientUserId,
            actorUserId,
            type,
            entityType,
            entityId,
            now);
        await repository.InsertAsync(notification, cancellationToken: cancellationToken);
        return notification;
    }

    public async Task<NotificationPageResponse> GetNotificationsAsync(
        Guid recipientUserId,
        NotificationPageRequest request,
        CancellationToken cancellationToken = default)
    {
        var before = request.Before;
        var limit = request.Limit;
        var entityType = request.EntityType;

        var cursor = string.IsNullOrWhiteSpace(before)
            ? (NotificationCursor?)null
            : NotificationCursor.Decode(before);
        var query = visibility.VisibleNotifications(recipientUserId);
        if (entityType is { } requestedEntityType)
        {
            query = query.Where(notification => notification.EntityType == requestedEntityType);
        }

        if (cursor is not null)
        {
            query = query.Where(notification =>
                notification.CreatedAtUtc < cursor.CreatedAtUtc ||
                (notification.CreatedAtUtc == cursor.CreatedAtUtc &&
                 notification.Id.CompareTo(cursor.Id) < 0));
        }

        var visible = await query
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .ThenByDescending(notification => notification.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);

        var page = visible.Take(limit).ToList();
        var hasMore = visible.Count > limit;
        return new NotificationPageResponse(
            await ToResponsesAsync(page, cancellationToken),
            hasMore ? new NotificationCursor(page[^1].CreatedAtUtc, page[^1].Id).Encode() : null);
    }

    public Task<int> GetUnreadCountAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default) =>
        visibility.VisibleNotifications(recipientUserId)
            .CountAsync(notification => !notification.IsRead, cancellationToken);

    internal async Task<(IReadOnlyList<Notification> Items, int Total)> GetUnreadFriendRequestNotificationsAsync(
        Guid recipientUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = visibility.VisibleFriendRequestNotifications(recipientUserId).AsNoTracking()
            .Where(notification => !notification.IsRead);
        var total = await query.CountAsync(cancellationToken);
        var notifications = await query
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .ThenByDescending(notification => notification.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        return (notifications, total);
    }

    internal async Task<bool> MarkFriendRequestNotificationReadAsync(
        Guid recipientUserId,
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        var notification = await repository.QueryFriendRequestNotifications(recipientUserId).SingleOrDefaultAsync(
            item => item.Id == notificationId || item.LegacyFriendNotificationId == notificationId,
            cancellationToken);
        return notification is not null && await MarkReadAsync(recipientUserId, notification.Id, cancellationToken);
    }

    public async Task<bool> MarkReadAsync(
        Guid recipientUserId,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var notification = await repository.FindNotificationForUpdateAsync(notificationId, recipientUserId, cancellationToken);
        if (notification is null)
        {
            return false;
        }

        notification.MarkRead(timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task MarkAllReadAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var unread = await repository.LoadUnreadNotificationsForUpdateAsync(recipientUserId, cancellationToken);
        foreach (var notification in unread)
        {
            notification.MarkRead(now);
        }

        if (unread.Count > 0)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task PublishAsync(
        Notification notification,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!await visibility.CanSurfaceAsync(notification, cancellationToken))
            {
                return;
            }

            var response = (await ToResponsesAsync([notification], cancellationToken))[0];
            await SendRealtimeAsync(response, cancellationToken);
        }
        catch (Exception)
        {
            // Realtime delivery is best effort. Persisted notifications remain the source of truth.
        }
    }

    private async Task PublishEventNotificationsAsync(
        IReadOnlyList<Notification> notifications,
        CancellationToken cancellationToken)
    {
        if (notifications.Count == 0) return;

        try
        {
            var visibleIds = await repository.LoadVisibleEventNotificationIdsAsync(
                notifications.Select(notification => notification.Id).ToArray(), cancellationToken);
            var visibleNotifications = notifications.Where(notification => visibleIds.Contains(notification.Id)).ToList();
            if (visibleNotifications.Count == 0) return;

            var responses = await ToResponsesAsync(visibleNotifications, cancellationToken);
            await Parallel.ForEachAsync(responses,
                new ParallelOptions
                {
                    MaxDegreeOfParallelism = MaximumRealtimeConcurrency,
                    CancellationToken = cancellationToken
                },
                async (response, sendCancellationToken) =>
                {
                    try
                    {
                        await SendRealtimeAsync(response, sendCancellationToken);
                    }
                    catch (Exception exception)
                    {
                        logger.LogWarning(exception, "Realtime delivery failed for notification {NotificationId}", response.Id);
                    }
                });
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Realtime delivery failed for an event notification batch.");
        }
    }

    internal async Task PublishAnnouncementAsync(SystemAnnouncement announcement)
    {
        // Inbox delivery is already committed. Limit the time spent notifying live connections.
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var content = new NotificationAnnouncementResponse(announcement.Title, announcement.Body);
        try
        {
            await Parallel.ForEachAsync(announcementsRepository.QueryRecipients(announcement.Id),
                new ParallelOptions { MaxDegreeOfParallelism = MaximumRealtimeConcurrency, CancellationToken = timeout.Token },
                async (notification, cancellationToken) =>
                {
                    var response = NotificationsMapper.ToNotificationResponse(notification, null, null, null, null, null);
                    await SendRealtimeAsync(response with { Announcement = content }, cancellationToken);
                });
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            logger.LogWarning("Realtime delivery timed out for announcement {AnnouncementId}", announcement.Id);
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Realtime delivery failed for announcement {AnnouncementId}", announcement.Id);
        }
    }

    private Task SendRealtimeAsync(NotificationResponse response, CancellationToken cancellationToken) =>
        hubContext.Clients.User(response.RecipientUserId.ToString())
            .SendAsync("NotificationReceived", response, cancellationToken);

    private async Task<IReadOnlyList<NotificationResponse>> ToResponsesAsync(
        IReadOnlyList<Notification> notifications,
        CancellationToken cancellationToken)
    {
        var announcementIds = notifications
            .Where(notification => notification.Type == NotificationType.SYSTEM_ANNOUNCEMENT && notification.EntityId is not null)
            .Select(notification => notification.EntityId!.Value)
            .Distinct()
            .ToArray();
        var announcements = announcementIds.Length == 0
            ? new Dictionary<Guid, SystemAnnouncement>()
            : await announcementsRepository.LoadAsync(announcementIds, cancellationToken);
        var commentIds = notifications
            .Where(notification => notification.EntityType == NotificationEntityType.COMMENT && notification.EntityId is not null)
            .Select(notification => notification.EntityId!.Value)
            .Distinct()
            .ToArray();
        var commentPostIds = commentIds.Length == 0
            ? new Dictionary<Guid, Guid>()
            : await repository.LoadCommentPostIdsAsync(commentIds, cancellationToken);
        var eventInviteIds = notifications
            .Where(notification => notification.Type == NotificationType.EVENT_INVITE && notification.EntityId is not null)
            .Select(notification => notification.EntityId!.Value)
            .Distinct()
            .ToArray();
        var eventInviteEventIds = eventInviteIds.Length == 0
            ? new Dictionary<Guid, Guid>()
            : await repository.LoadEventInviteEventIdsAsync(eventInviteIds, cancellationToken);
        var groupInviteIds = notifications
            .Where(notification => notification.EntityType == NotificationEntityType.GROUP_INVITE && notification.EntityId is not null)
            .Select(notification => notification.EntityId!.Value)
            .Distinct()
            .ToArray();
        var groupInviteGroupIds = groupInviteIds.Length == 0
            ? new Dictionary<Guid, Guid>()
            : await repository.LoadGroupInviteGroupIdsAsync(groupInviteIds, cancellationToken);
        var groupJoinRequestIds = notifications
            .Where(notification => notification.EntityType == NotificationEntityType.GROUP_JOIN_REQUEST && notification.EntityId is not null)
            .Select(notification => notification.EntityId!.Value)
            .Distinct()
            .ToArray();
        var groupJoinRequestGroupIds = groupJoinRequestIds.Length == 0
            ? new Dictionary<Guid, Guid>()
            : await repository.LoadGroupJoinRequestGroupIdsAsync(groupJoinRequestIds, cancellationToken);
        var pageInvitationIds = notifications
            .Where(notification => notification.EntityType == NotificationEntityType.PAGE_ROLE_INVITATION && notification.EntityId is not null)
            .Select(notification => notification.EntityId!.Value)
            .Distinct()
            .ToArray();
        var pageInvitationTargets = pageInvitationIds.Length == 0
            ? new Dictionary<Guid, PageInvitationTarget>()
            : await (from invitation in repository.QueryPageRoleInvitations()
                     join page in repository.QueryPages() on invitation.PageId equals page.Id
                     where pageInvitationIds.Contains(invitation.Id) && page.DeletedAtUtc == null
                     select new PageInvitationTarget(invitation.Id, page.Id, page.Username))
                .ToDictionaryAsync(target => target.InvitationId, cancellationToken);
        var actorUserIds = notifications
            .Where(notification => notification.ActorUserId is not null)
            .Select(notification => notification.ActorUserId!.Value)
            .Distinct()
            .ToArray();
        var profiles = await userProfiles.LoadAuthorIdentitiesAsync(actorUserIds, cancellationToken);

        return notifications.Select(notification =>
        {
            var profile = notification.ActorUserId is Guid actorId ? profiles.GetValueOrDefault(actorId) : null;
            var pageTarget = notification.EntityType == NotificationEntityType.PAGE_ROLE_INVITATION && notification.EntityId is Guid invitationId
                ? pageInvitationTargets.GetValueOrDefault(invitationId)
                : null;
            Guid? parentEntityId = notification.EntityId is Guid entityId
                ? notification.EntityType switch
                {
                    NotificationEntityType.COMMENT => commentPostIds.GetValueOrDefault(entityId),
                    NotificationEntityType.EVENT when notification.Type == NotificationType.EVENT_INVITE => eventInviteEventIds.GetValueOrDefault(entityId),
                    NotificationEntityType.GROUP_INVITE => groupInviteGroupIds.GetValueOrDefault(entityId),
                    NotificationEntityType.GROUP_JOIN_REQUEST => groupJoinRequestGroupIds.GetValueOrDefault(entityId),
                    NotificationEntityType.PAGE_ROLE_INVITATION => pageTarget?.PageId,
                    _ => null
                }
                : null;
            if (parentEntityId == Guid.Empty) parentEntityId = null;
            var response = NotificationsMapper.ToNotificationResponse(
                notification, null,
                profile?.DisplayName, parentEntityId, profile?.AvatarUrl, pageTarget?.Username);
            return notification.Type == NotificationType.SYSTEM_ANNOUNCEMENT &&
                notification.EntityId is Guid announcementId && announcements.TryGetValue(announcementId, out var announcement)
                ? response with { Announcement = new(announcement.Title, announcement.Body) }
                : response;
        }).ToList();
    }


    private sealed record PageInvitationTarget(Guid InvitationId, Guid PageId, string Username);
}
