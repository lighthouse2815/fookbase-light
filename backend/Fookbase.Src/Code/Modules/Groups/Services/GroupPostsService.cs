using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Groups.Common;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupPostsService(
    GroupsRepository groupsRepository,
    GroupPostAccessService groupPostAccessService,
    UserBlockService userBlockService,
    PostsUseCase postsUseCase,
    PostResponseLoader postResponseLoader)
{
    public async Task<GroupFeedPageResponse> GetFeedAsync(
        Guid actorUserId,
        GroupPageRequest request,
        CancellationToken cancellationToken = default)
    {
        var cursorValue = request.Cursor;
        var limit = request.Limit;

        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var blockedUserIds = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var joinedGroupIds = groupsRepository.QueryJoinedGroupIds(actorUserId);
        var query = groupsRepository.QueryJoinedGroupPosts(joinedGroupIds, blockedUserIds);
        if (cursor is not null)
        {
            query = query.Where(post =>
                post.CreatedAtUtc < cursor.CreatedAtUtc ||
                (post.CreatedAtUtc == cursor.CreatedAtUtc && post.Id.CompareTo(cursor.Id) < 0));
        }

        var candidates = await query
            .OrderByDescending(post => post.CreatedAtUtc)
            .ThenByDescending(post => post.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToList();
        var groupIds = page.Select(post => post.ContainerId).Distinct().ToArray();
        var groups = await groupsRepository.LoadGroupsAsync(groupIds, cancellationToken);
        var roles = await groupsRepository.LoadRolesAsync(actorUserId, groupIds, cancellationToken);
        var posts = await postResponseLoader.LoadResponsesAsync(page, actorUserId, cancellationToken);
        var items = posts.Zip(page, (post, entity) => new { Post = post, GroupId = entity.ContainerId })
            .Where(item => groups.ContainsKey(item.GroupId))
            .Select(item => new GroupFeedItemResponse(
                GroupsMapper.ToGroupResponse(
                    groups[item.GroupId],
                    groups[item.GroupId].MemberCount,
                    roles.GetValueOrDefault(item.GroupId)),
                item.Post))
            .ToList();
        return new GroupFeedPageResponse(
            items,
            candidates.Count > limit ? GroupCursor.Encode(page[^1].CreatedAtUtc, page[^1].Id) : null);
    }

    public async Task<PostResponse> CreatePostAsync(
        Guid actorUserId,
        Guid groupId,
        CreatePostRequest request,
        CancellationToken cancellationToken = default)
    {
        if (await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken) is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        return await postsUseCase.CreateGroupPostAsync(
            actorUserId, groupId, request.Content, request.MediaIds ?? [], cancellationToken, request.TextBackground);
    }

    public async Task<GroupCursorPageResponse<PostResponse>> GetPostsAsync(
        Guid groupId,
        Guid? viewerUserId,
        GroupPageRequest request,
        CancellationToken cancellationToken = default)
    {
        var cursorValue = request.Cursor;
        var limit = request.Limit;

        var group = await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null ||
            !await groupPostAccessService.CanViewGroupAsync(group, viewerUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        IReadOnlySet<Guid> blockedUserIds = viewerUserId is null
            ? new HashSet<Guid>()
            : (await userBlockService.GetAccessSnapshotAsync(viewerUserId.Value, cancellationToken)).BlockedUserIds;
        var query = groupsRepository.QueryGroupPosts(groupId, blockedUserIds);
        if (cursor is not null)
        {
            query = query.Where(post =>
                post.CreatedAtUtc < cursor.CreatedAtUtc ||
                (post.CreatedAtUtc == cursor.CreatedAtUtc &&
                 post.Id.CompareTo(cursor.Id) < 0));
        }

        var candidates = await query
            .OrderByDescending(post => post.CreatedAtUtc)
            .ThenByDescending(post => post.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToList();
        var items = await postResponseLoader.LoadResponsesAsync(page, viewerUserId, cancellationToken);
        return new GroupCursorPageResponse<PostResponse>(
            items,
            candidates.Count > limit ? GroupCursor.Encode(page[^1].CreatedAtUtc, page[^1].Id) : null);
    }

    public async Task RemovePostAsync(
        Guid actorUserId,
        Guid groupId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        if (!await groupPostAccessService.CanModerateGroupAsync(actorUserId, groupId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        var post = await groupsRepository.FindGroupPostForModerationAsync(postId, groupId, cancellationToken);
        if (post is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        var deleted = await postsUseCase.DeletePostForModerationAsync(postId, cancellationToken);
        if (!deleted.Succeeded)
        {
            throw new BusinessException(deleted.Error!);
        }
    }
}
