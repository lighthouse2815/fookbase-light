using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupPostAccessService(GroupsRepository groupsRepository)
{
    public async Task<bool> CanViewGroupAsync(
        Guid groupId,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var group = await groupsRepository.FindGroupForAccessAsync(groupId, cancellationToken);
        return group is not null &&
            await CanViewGroupAsync(group, viewerUserId, cancellationToken);
    }

    public async Task<bool> CanViewGroupAsync(
        Group group,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        if (group.DeletedAtUtc is not null)
        {
            return false;
        }

        if (group.Privacy == GroupPrivacy.PUBLIC)
        {
            return true;
        }

        return viewerUserId is not null &&
            await IsActiveMemberAsync(group.Id, viewerUserId.Value, cancellationToken);
    }

    public Task<bool> IsActiveMemberAsync(
        Guid groupId,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        groupsRepository.IsActiveMemberAsync(groupId, userId, cancellationToken);

    internal async Task<bool> CanModerateGroupAsync(
        Guid actorUserId,
        Guid groupId,
        CancellationToken cancellationToken)
    {
        if (await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken) is null)
        {
            return false;
        }

        return await groupsRepository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken) is GroupMemberRole.OWNER
            or GroupMemberRole.ADMIN
            or GroupMemberRole.MODERATOR;
    }

    public async Task<bool> CanCreatePostAsync(
        Guid groupId,
        Guid userId,
        CancellationToken cancellationToken = default) =>
        await groupsRepository.IsActivePublicGroupAsync(groupId, cancellationToken) &&
        await IsActiveMemberAsync(groupId, userId, cancellationToken);

    public Task<bool> CanAccessPostAsync(
        Post post,
        PostViewerContext? viewer,
        CancellationToken cancellationToken = default) =>
        ApplyDirectAccess(groupsRepository.QueryPosts(), viewer)
            .AnyAsync(item => item.Id == post.Id, cancellationToken);

    public IQueryable<Post> ApplyDirectAccess(
        IQueryable<Post> posts,
        PostViewerContext? viewer)
    {
        var activePosts = posts.Where(post =>
            post.DeletedAtUtc == null && post.ContainerType == PostContainerType.GROUP);
        if (viewer is null)
        {
            return groupsRepository.ApplyPublicGroupAccess(activePosts);
        }

        var viewerUserId = viewer.UserId;
        var blockedUserIds = viewer.BlockedUserIds;
        return groupsRepository.ApplyMemberGroupAccess(activePosts, viewerUserId, blockedUserIds);
    }

    public async Task<bool> CanParticipateAsync(
        Post post,
        PostViewerContext actor,
        CancellationToken cancellationToken = default) =>
        post.ContainerType == PostContainerType.GROUP &&
        !actor.BlockedUserIds.Contains(post.AuthorUserId) &&
        await IsActiveMemberAsync(post.ContainerId, actor.UserId, cancellationToken);
}
