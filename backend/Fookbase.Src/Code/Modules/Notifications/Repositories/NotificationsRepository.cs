using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Users.Entities;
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

    internal IQueryable<Notification> QueryRecipientNotifications(Guid recipientUserId) =>
        dbContext.Notifications.AsNoTracking()
            .Where(notification => notification.RecipientUserId == recipientUserId);

    internal Task<List<Notification>> LoadUnreadNotificationsAsync(
        Guid recipientUserId,
        CancellationToken cancellationToken) =>
        dbContext.Notifications.AsNoTracking()
            .Where(notification => notification.RecipientUserId == recipientUserId && !notification.IsRead)
            .ToListAsync(cancellationToken);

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

    internal Task<bool> HasActorBlockAsync(
        Guid recipientUserId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AsNoTracking().AnyAsync(
            block =>
                (block.BlockerUserId == recipientUserId &&
                 block.BlockedAccountId == actorUserId) ||
                (block.BlockerUserId == actorUserId &&
                 block.BlockedAccountId == recipientUserId),
            cancellationToken);

    internal Task<bool> IsPagePostAsync(Guid entityId, CancellationToken cancellationToken) =>
        dbContext.Posts.AsNoTracking().AnyAsync(post =>
            post.Id == entityId && post.ContainerType == PostContainerType.PAGE, cancellationToken);

    internal Task<bool> IsPageCommentAsync(Guid entityId, CancellationToken cancellationToken) =>
        (from comment in dbContext.Comments.AsNoTracking()
         join post in dbContext.Posts.AsNoTracking() on comment.PostId equals post.Id
         where comment.Id == entityId && post.ContainerType == PostContainerType.PAGE
         select comment.Id).AnyAsync(cancellationToken);

    internal Task<Story?> FindStoryAsync(Guid storyId, CancellationToken cancellationToken) =>
        dbContext.Stories.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == storyId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<bool> HasStoryAuthorBlockAsync(Guid recipientUserId, Story story, CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AsNoTracking().AnyAsync(
            block =>
                (block.BlockerUserId == recipientUserId && block.BlockedAccountId == story.AuthorUserId) ||
                (block.BlockerUserId == story.AuthorUserId && block.BlockedAccountId == recipientUserId),
            cancellationToken);

    internal Task<bool> HasStoryAuthorFriendshipAsync(
        Guid recipientUserId,
        Story story,
        CancellationToken cancellationToken) =>
        dbContext.Friendships.AsNoTracking().AnyAsync(
            friendship =>
                (friendship.User1Id == recipientUserId && friendship.User2Id == story.AuthorUserId) ||
                (friendship.User1Id == story.AuthorUserId && friendship.User2Id == recipientUserId),
            cancellationToken);

    internal Task<Guid?> FindPostIdAsync(Guid commentId, CancellationToken cancellationToken) =>
        dbContext.Comments.AsNoTracking()
            .Where(comment => comment.Id == commentId && comment.DeletedAtUtc == null)
            .Select(comment => (Guid?)comment.PostId)
            .SingleOrDefaultAsync(cancellationToken);

    internal Task<Post?> FindPostAsync(Guid postId, CancellationToken cancellationToken) =>
        dbContext.Posts.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == postId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<bool> HasPostAuthorBlockAsync(Guid recipientUserId, Post post, CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AsNoTracking().AnyAsync(
                block =>
                    (block.BlockerUserId == recipientUserId && block.BlockedAccountId == post.AuthorUserId) ||
                    (block.BlockerUserId == post.AuthorUserId && block.BlockedAccountId == recipientUserId),
                cancellationToken);

    internal Task<bool> HasPostAuthorFriendshipAsync(Guid recipientUserId, Post post, CancellationToken cancellationToken) =>
        dbContext.Friendships.AsNoTracking().AnyAsync(
            friendship =>
                (friendship.User1Id == recipientUserId && friendship.User2Id == post.AuthorUserId) ||
                (friendship.User1Id == post.AuthorUserId && friendship.User2Id == recipientUserId),
            cancellationToken);

    internal Task<Group?> FindActiveGroupAsync(Guid groupId, CancellationToken cancellationToken) =>
        dbContext.Groups.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == groupId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<bool> IsGroupMemberAsync(Guid groupId, Guid recipientUserId, CancellationToken cancellationToken) =>
        dbContext.GroupMembers.AsNoTracking().AnyAsync(
            member => member.GroupId == groupId && member.UserId == recipientUserId,
            cancellationToken);

    internal Task<Page?> FindActivePageAsync(Guid pageId, CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == pageId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<bool> IsPageMemberAsync(Guid pageId, Guid recipientUserId, CancellationToken cancellationToken) =>
        dbContext.PageMembers.AsNoTracking().AnyAsync(
            member => member.PageId == pageId && member.UserId == recipientUserId,
            cancellationToken);

    internal Task<bool> HasPendingPageInvitationAsync(
        Guid invitationId,
        Guid recipientUserId,
        CancellationToken cancellationToken) =>
        (from invitation in dbContext.PageRoleInvitations.AsNoTracking()
         join page in dbContext.Pages.AsNoTracking() on invitation.PageId equals page.Id
         where invitation.Id == invitationId && invitation.InviteeUserId == recipientUserId &&
               invitation.Status == Fookbase.Api.Modules.Pages.Domain.Enums.PageRoleInvitationStatus.PENDING &&
               page.DeletedAtUtc == null
         select invitation.Id).AnyAsync(cancellationToken);

    internal Task<bool> HasPendingGroupJoinRequestAsync(
        Guid recipientUserId,
        Guid requestId,
        CancellationToken cancellationToken) =>
        (from request in dbContext.GroupJoinRequests.AsNoTracking()
         join itemGroup in dbContext.Groups.AsNoTracking() on request.GroupId equals itemGroup.Id
         join member in dbContext.GroupMembers.AsNoTracking()
             on new { request.GroupId, UserId = recipientUserId }
             equals new { member.GroupId, member.UserId }
         where request.Id == requestId &&
               request.RequesterUserId == recipientUserId &&
               itemGroup.DeletedAtUtc == null
         select request.Id).AnyAsync(cancellationToken);

    internal Task<bool> HasPendingGroupInvitationAsync(
        Guid inviteId,
        Guid recipientUserId,
        CancellationToken cancellationToken) =>
        (from invite in dbContext.GroupInvites.AsNoTracking()
         join itemGroup in dbContext.Groups.AsNoTracking() on invite.GroupId equals itemGroup.Id
         where invite.Id == inviteId &&
               invite.InviteeUserId == recipientUserId &&
               itemGroup.DeletedAtUtc == null
         select invite.Id).AnyAsync(cancellationToken);

    internal Task<bool> HasEventInvitationAsync(
        Notification notification,
        Guid recipientUserId,
        CancellationToken cancellationToken) =>
        dbContext.EventInvitations.AsNoTracking().AnyAsync(invitation =>
            invitation.Id == notification.EntityId && invitation.InviteeUserId == recipientUserId &&
            invitation.Status == Fookbase.Api.Modules.Events.Domain.Enums.EventInvitationStatus.PENDING &&
            dbContext.Events.Any(item => item.Id == invitation.EventId && item.DeletedAtUtc == null &&
                item.Status == Fookbase.Api.Modules.Events.Domain.Enums.EventStatus.PUBLISHED), cancellationToken);

    internal Task<bool> HasActiveEventAsync(
        Notification notification,
        Guid recipientUserId,
        CancellationToken cancellationToken) =>
        dbContext.Events.AsNoTracking().AnyAsync(item => item.Id == notification.EntityId &&
            item.DeletedAtUtc == null && item.Status != Fookbase.Api.Modules.Events.Domain.Enums.EventStatus.DRAFT &&
            (item.Privacy == Fookbase.Api.Modules.Events.Domain.Enums.EventPrivacy.PUBLIC ||
             dbContext.EventParticipants.Any(participant => participant.EventId == item.Id && participant.UserId == recipientUserId) ||
             dbContext.EventInvitations.Any(invitation => invitation.EventId == item.Id && invitation.InviteeUserId == recipientUserId &&
                 invitation.Status == Fookbase.Api.Modules.Events.Domain.Enums.EventInvitationStatus.PENDING)), cancellationToken);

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
