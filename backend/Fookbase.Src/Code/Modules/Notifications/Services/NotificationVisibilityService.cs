using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Repositories;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Notifications.Services;

public sealed class NotificationVisibilityService(NotificationsRepository repository, TimeProvider timeProvider)
{
    internal IQueryable<Notification> VisibleFriendRequestNotifications(Guid recipientUserId) =>
        repository.QueryVisibleFriendRequestNotifications(recipientUserId);

    internal async Task<bool> CanSurfaceAsync(
        Notification notification,
        Guid recipientUserId,
        CancellationToken cancellationToken)
    {
        if (notification.EntityType == NotificationEntityType.FRIEND_REQUEST)
        {
            return await VisibleFriendRequestNotifications(recipientUserId)
                .AnyAsync(item => item.Id == notification.Id, cancellationToken);
        }

        if (notification.ActorUserId is not null &&
            !await IsPageContentNotificationAsync(notification, cancellationToken) &&
            await repository.HasActorBlockAsync(recipientUserId, notification.ActorUserId.Value, cancellationToken))
        {
            return false;
        }

        return notification.EntityType switch
        {
            NotificationEntityType.POST => notification.EntityId is not null &&
                await CanAccessPostAsync(recipientUserId, notification.EntityId.Value, cancellationToken),
            NotificationEntityType.COMMENT => notification.EntityId is not null &&
                await CanAccessCommentAsync(recipientUserId, notification.EntityId.Value, cancellationToken),
            NotificationEntityType.GROUP => notification.EntityId is not null &&
                await CanAccessGroupAsync(recipientUserId, notification.EntityId.Value, cancellationToken),
            NotificationEntityType.GROUP_JOIN_REQUEST => notification.EntityId is not null &&
                await CanSurfaceGroupJoinRequestAsync(
                    recipientUserId,
                    notification.EntityId.Value,
                    cancellationToken),
            NotificationEntityType.GROUP_INVITE => notification.EntityId is not null &&
                await CanSurfaceGroupInviteAsync(
                    recipientUserId,
                    notification.EntityId.Value,
                    cancellationToken),
            NotificationEntityType.STORY => notification.EntityId is not null &&
                await CanAccessStoryAsync(recipientUserId, notification.EntityId.Value, cancellationToken),
            NotificationEntityType.PAGE => notification.EntityId is not null &&
                await CanAccessPageAsync(recipientUserId, notification.EntityId.Value, cancellationToken),
            NotificationEntityType.PAGE_ROLE_INVITATION => notification.EntityId is not null &&
                await CanSurfacePageRoleInvitationAsync(recipientUserId, notification.EntityId.Value, cancellationToken),
            NotificationEntityType.EVENT => notification.EntityId is not null &&
                await CanSurfaceEventAsync(notification, recipientUserId, cancellationToken),
            _ => true
        };
    }

    private Task<bool> IsPageContentNotificationAsync(Notification notification, CancellationToken cancellationToken)
    {
        if (notification.EntityId is null)
        {
            return Task.FromResult(false);
        }

        return notification.EntityType switch
        {
            NotificationEntityType.POST => repository.IsPagePostAsync(notification.EntityId.Value, cancellationToken),
            NotificationEntityType.COMMENT =>
                repository.IsPageCommentAsync(notification.EntityId.Value, cancellationToken),
            _ => Task.FromResult(false)
        };
    }

    private async Task<bool> CanAccessStoryAsync(
        Guid recipientUserId,
        Guid storyId,
        CancellationToken cancellationToken)
    {
        var story = await repository.FindStoryAsync(storyId, cancellationToken);
        if (story is null)
        {
            return false;
        }

        if (story.AuthorUserId == recipientUserId)
        {
            return true;
        }

        if (story.ExpiresAtUtc <= timeProvider.GetUtcNow() ||
            await repository.HasStoryAuthorBlockAsync(recipientUserId, story, cancellationToken))
        {
            return false;
        }

        if (story.Privacy == PostPrivacy.PUBLIC)
        {
            return true;
        }

        return story.Privacy == PostPrivacy.FRIENDS &&
            await repository.HasStoryAuthorFriendshipAsync(recipientUserId, story, cancellationToken);
    }

    private async Task<bool> CanAccessCommentAsync(
        Guid recipientUserId,
        Guid commentId,
        CancellationToken cancellationToken)
    {
        var postId = await repository.FindPostIdAsync(commentId, cancellationToken);
        return postId is not null &&
            await CanAccessPostAsync(recipientUserId, postId.Value, cancellationToken);
    }

    private async Task<bool> CanAccessPostAsync(
        Guid recipientUserId,
        Guid postId,
        CancellationToken cancellationToken)
    {
        var post = await repository.FindPostAsync(postId, cancellationToken);
        if (post is null)
        {
            return false;
        }

        if (post.ContainerType == PostContainerType.GROUP)
        {
            return await CanAccessGroupAsync(recipientUserId, post.ContainerId, cancellationToken);
        }

        if (post.ContainerType == PostContainerType.PAGE)
        {
            return await CanAccessPageAsync(recipientUserId, post.ContainerId, cancellationToken);
        }

        if (post.AuthorUserId == recipientUserId)
        {
            return true;
        }

        if (await repository.HasPostAuthorBlockAsync(recipientUserId, post, cancellationToken))
        {
            return false;
        }

        if (post.Privacy == PostPrivacy.PUBLIC)
        {
            return true;
        }

        return post.Privacy == PostPrivacy.FRIENDS &&
            await repository.HasPostAuthorFriendshipAsync(recipientUserId, post, cancellationToken);
    }

    private async Task<bool> CanAccessGroupAsync(
        Guid recipientUserId,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        var group = await repository.FindActiveGroupAsync(groupId, cancellationToken);
        return group is not null &&
            (group.Privacy == Fookbase.Api.Modules.Groups.Domain.Enums.GroupPrivacy.PUBLIC ||
            await repository.IsGroupMemberAsync(groupId, recipientUserId, cancellationToken));
    }

    private async Task<bool> CanAccessPageAsync(
        Guid recipientUserId,
        Guid pageId,
        CancellationToken cancellationToken)
    {
        var page = await repository.FindActivePageAsync(pageId, cancellationToken);
        return page is not null &&
            (page.Status == Fookbase.Api.Modules.Pages.Domain.Enums.PageStatus.PUBLISHED ||
             await repository.IsPageMemberAsync(pageId, recipientUserId, cancellationToken));
    }

    private Task<bool> CanSurfacePageRoleInvitationAsync(
        Guid recipientUserId,
        Guid invitationId,
        CancellationToken cancellationToken) =>
        repository.HasPendingPageInvitationAsync(invitationId, recipientUserId, cancellationToken);

    private Task<bool> CanSurfaceGroupJoinRequestAsync(
        Guid recipientUserId,
        Guid requestId,
        CancellationToken cancellationToken) =>
        repository.HasPendingGroupJoinRequestAsync(recipientUserId, requestId, cancellationToken);

    private Task<bool> CanSurfaceGroupInviteAsync(
        Guid recipientUserId,
        Guid inviteId,
        CancellationToken cancellationToken) =>
        repository.HasPendingGroupInvitationAsync(inviteId, recipientUserId, cancellationToken);

    private async Task<bool> CanSurfaceEventAsync(
        Notification notification,
        Guid recipientUserId,
        CancellationToken cancellationToken)
    {
        if (notification.Type == NotificationType.EVENT_INVITE)
        {
            return await repository.HasEventInvitationAsync(notification, recipientUserId, cancellationToken);
        }

        return await repository.HasActiveEventAsync(notification, recipientUserId, cancellationToken);
    }
}
