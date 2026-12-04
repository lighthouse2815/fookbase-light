using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Profile.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Notifications.Repositories;

public sealed class NotificationsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Notification>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<Notification?> FindUnreadForUpdateAsync(
        Guid recipientUserId,
        Guid? actorUserId,
        NotificationType type,
        NotificationEntityType? entityType,
        Guid? entityId,
        CancellationToken cancellationToken) =>
        FindAsync(
            notification =>
                notification.RecipientUserId == recipientUserId &&
                notification.ActorUserId == actorUserId &&
                notification.Type == type &&
                notification.EntityType == entityType &&
                notification.EntityId == entityId &&
                !notification.IsRead, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<Notification?> FindNotificationForUpdateAsync(
        Guid notificationId,
        Guid recipientUserId,
        CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Id == notificationId && item.RecipientUserId == recipientUserId, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<List<Notification>> LoadUnreadNotificationsForUpdateAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken) =>
        dbContext.Notifications
            .Where(notification => notification.RecipientUserId == recipientUserId && !notification.IsRead)
            .ToListAsync(cancellationToken);

    internal IQueryable<Notification> QueryFriendRequestNotifications(Guid recipientUserId) =>
        dbContext.Notifications.Where(notification =>
            notification.RecipientUserId == recipientUserId &&
            notification.ActorUserId != null && notification.EntityId != null &&
            notification.EntityType == NotificationEntityType.FRIEND_REQUEST &&
            (notification.Type == NotificationType.FRIEND_REQUEST_RECEIVED ||
             notification.Type == NotificationType.FRIEND_REQUEST_ACCEPTED));

    internal IQueryable<Notification> QueryVisibleNotifications(Guid recipientUserId, DateTimeOffset now)
    {
        var blockedUserIds = dbContext.BlockedUsers
            .Where(block => block.BlockerUserId == recipientUserId || block.BlockedAccountId == recipientUserId)
            .Select(block => block.BlockerUserId == recipientUserId ? block.BlockedAccountId : block.BlockerUserId);
        var friendUserIds = dbContext.Friendships
            .Where(friendship => friendship.User1Id == recipientUserId || friendship.User2Id == recipientUserId)
            .Select(friendship => friendship.User1Id == recipientUserId ? friendship.User2Id : friendship.User1Id);

        var groups = dbContext.Groups.Where(group => group.DeletedAtUtc == null);
        var pages = dbContext.Pages.Where(page => page.DeletedAtUtc == null);
        var visibleGroupIds = groups.Where(group => group.Privacy == GroupPrivacy.PUBLIC ||
            dbContext.GroupMembers.Any(member => member.GroupId == group.Id && member.UserId == recipientUserId))
            .Select(group => group.Id);
        var visiblePageIds = pages.Where(page => page.Status == PageStatus.PUBLISHED ||
            dbContext.PageMembers.Any(member => member.PageId == page.Id && member.UserId == recipientUserId))
            .Select(page => page.Id);

        var visiblePosts = dbContext.Posts.Where(post => post.DeletedAtUtc == null &&
            (post.ContainerType == PostContainerType.GROUP
                ? visibleGroupIds.Contains(post.ContainerId)
                : post.ContainerType == PostContainerType.PAGE
                    ? visiblePageIds.Contains(post.ContainerId)
                    : post.AuthorUserId == recipientUserId ||
                      !blockedUserIds.Contains(post.AuthorUserId) &&
                      (post.Privacy == PostPrivacy.PUBLIC ||
                       post.Privacy == PostPrivacy.FRIENDS && friendUserIds.Contains(post.AuthorUserId))));
        var visibleCommentIds = dbContext.Comments
            .Where(comment => comment.DeletedAtUtc == null && visiblePosts.Any(post => post.Id == comment.PostId))
            .Select(comment => comment.Id);

        // Page content is represented by the page rather than the individual actor.
        var pagePostIds = dbContext.Posts.Where(post => post.ContainerType == PostContainerType.PAGE)
            .Select(post => post.Id);
        var pageCommentIds = dbContext.Comments.Where(comment => pagePostIds.Contains(comment.PostId))
            .Select(comment => comment.Id);

        var visibleStoryIds = dbContext.Stories.Where(story => story.DeletedAtUtc == null &&
            (story.AuthorUserId == recipientUserId ||
             story.ExpiresAtUtc > now && !blockedUserIds.Contains(story.AuthorUserId) &&
             (story.Privacy == PostPrivacy.PUBLIC ||
              story.Privacy == PostPrivacy.FRIENDS && friendUserIds.Contains(story.AuthorUserId))))
            .Select(story => story.Id);

        var visibleGroupJoinRequestIds = dbContext.GroupJoinRequests
            .Where(request => request.RequesterUserId == recipientUserId &&
                groups.Any(group => group.Id == request.GroupId) &&
                dbContext.GroupMembers.Any(member => member.GroupId == request.GroupId && member.UserId == recipientUserId))
            .Select(request => request.Id);
        var visibleGroupInviteIds = dbContext.GroupInvites
            .Where(invite => invite.InviteeUserId == recipientUserId && groups.Any(group => group.Id == invite.GroupId))
            .Select(invite => invite.Id);
        var visiblePageInviteIds = dbContext.PageRoleInvitations
            .Where(invite => invite.InviteeUserId == recipientUserId && invite.Status == PageRoleInvitationStatus.PENDING &&
                pages.Any(page => page.Id == invite.PageId))
            .Select(invite => invite.Id);

        var pendingEventInvites = dbContext.EventInvitations.Where(invite =>
            invite.InviteeUserId == recipientUserId && invite.Status == EventInvitationStatus.PENDING);
        var activeEvents = dbContext.Events.Where(item => item.DeletedAtUtc == null);
        var visibleEventInviteIds = pendingEventInvites.Where(invite =>
                activeEvents.Any(item => item.Id == invite.EventId && item.Status == EventStatus.PUBLISHED))
            .Select(invite => invite.Id);
        var visibleEventIds = activeEvents.Where(item => item.Status != EventStatus.DRAFT &&
            (item.Privacy == EventPrivacy.PUBLIC ||
             dbContext.EventParticipants.Any(participant => participant.EventId == item.Id && participant.UserId == recipientUserId) ||
             pendingEventInvites.Any(invite => invite.EventId == item.Id)))
            .Select(item => item.Id);

        var visibleFriendRequests = QueryVisibleFriendRequestNotifications(recipientUserId);
        return dbContext.Notifications.AsNoTracking()
            .Where(notification => notification.RecipientUserId == recipientUserId)
            .Where(notification => notification.EntityType == NotificationEntityType.FRIEND_REQUEST
                ? visibleFriendRequests.Any(request => request.Id == notification.Id)
                : notification.ActorUserId == null || !blockedUserIds.Contains(notification.ActorUserId.Value) ||
                  notification.EntityType == NotificationEntityType.POST && pagePostIds.Any(id => id == notification.EntityId) ||
                  notification.EntityType == NotificationEntityType.COMMENT && pageCommentIds.Any(id => id == notification.EntityId))
            .Where(notification =>
                (notification.EntityType != NotificationEntityType.POST || visiblePosts.Any(post => post.Id == notification.EntityId)) &&
                (notification.EntityType != NotificationEntityType.COMMENT || visibleCommentIds.Any(id => id == notification.EntityId)) &&
                (notification.EntityType != NotificationEntityType.GROUP || visibleGroupIds.Any(id => id == notification.EntityId)) &&
                (notification.EntityType != NotificationEntityType.GROUP_JOIN_REQUEST || visibleGroupJoinRequestIds.Any(id => id == notification.EntityId)) &&
                (notification.EntityType != NotificationEntityType.GROUP_INVITE || visibleGroupInviteIds.Any(id => id == notification.EntityId)) &&
                (notification.EntityType != NotificationEntityType.STORY || visibleStoryIds.Any(id => id == notification.EntityId)) &&
                (notification.EntityType != NotificationEntityType.PAGE || visiblePageIds.Any(id => id == notification.EntityId)) &&
                (notification.EntityType != NotificationEntityType.PAGE_ROLE_INVITATION || visiblePageInviteIds.Any(id => id == notification.EntityId)) &&
                (notification.EntityType != NotificationEntityType.EVENT ||
                 (notification.Type == NotificationType.EVENT_INVITE
                     ? visibleEventInviteIds.Any(id => id == notification.EntityId)
                     : visibleEventIds.Any(id => id == notification.EntityId))));
    }

    internal Task<Dictionary<Guid, Guid>> LoadCommentPostIdsAsync(Guid[] commentIds, CancellationToken cancellationToken) =>
        dbContext.Comments.AsNoTracking()
            .Where(comment => commentIds.Contains(comment.Id) && comment.DeletedAtUtc == null)
            .Select(comment => new { comment.Id, comment.PostId })
            .ToDictionaryAsync(item => item.Id, item => item.PostId, cancellationToken);

    internal Task<Dictionary<Guid, Guid>> LoadEventInviteEventIdsAsync(
        Guid[] eventInviteIds,
        CancellationToken cancellationToken) =>
        dbContext.EventInvitations.AsNoTracking()
            .Where(invitation => eventInviteIds.Contains(invitation.Id))
            .Select(invitation => new { invitation.Id, invitation.EventId })
            .ToDictionaryAsync(item => item.Id, item => item.EventId, cancellationToken);

    internal Task<Dictionary<Guid, Guid>> LoadGroupInviteGroupIdsAsync(
        Guid[] groupInviteIds,
        CancellationToken cancellationToken) =>
        dbContext.GroupInvites.AsNoTracking()
            .Where(invite => groupInviteIds.Contains(invite.Id))
            .ToDictionaryAsync(invite => invite.Id, invite => invite.GroupId, cancellationToken);

    internal Task<Dictionary<Guid, Guid>> LoadGroupJoinRequestGroupIdsAsync(
        Guid[] groupJoinRequestIds,
        CancellationToken cancellationToken) =>
        dbContext.GroupJoinRequests.AsNoTracking()
            .Where(request => groupJoinRequestIds.Contains(request.Id))
            .ToDictionaryAsync(request => request.Id, request => request.GroupId, cancellationToken);

    internal IQueryable<UserProfile> QueryProfiles(Guid[] actorUserIds) =>
        dbContext.UserProfiles.AsNoTracking()
            .Where(profile => actorUserIds.Contains(profile.UserId));

    internal IQueryable<PageRoleInvitation> QueryPageRoleInvitations() =>
        dbContext.PageRoleInvitations.AsNoTracking();

    internal IQueryable<Page> QueryPages() =>
        dbContext.Pages.AsNoTracking();

    internal IQueryable<Notification> QueryVisibleFriendRequestNotifications(Guid recipientUserId) =>
        QueryFriendRequestNotifications(recipientUserId).Where(notification =>
            dbContext.FriendRequests.Any(request => request.Id == notification.EntityId) &&
            !dbContext.BlockedUsers.Any(block =>
                (block.BlockerUserId == recipientUserId && block.BlockedAccountId == notification.ActorUserId) ||
                (block.BlockedAccountId == recipientUserId && block.BlockerUserId == notification.ActorUserId)));
}
