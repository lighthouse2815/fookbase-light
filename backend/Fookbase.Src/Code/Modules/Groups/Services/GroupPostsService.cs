using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Groups.Common;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupPostsService(
    GroupsRepository repository,
    GroupPostAccessService groupPostAccessService,
    RelationshipQueryService relationshipQueries,
    PostsUseCase postsUseCase,
    PostResponseLoader postResponses)
{
    public async Task<ApplicationResult<GroupFeedPageResponse>> GetFeedAsync(
        Guid actorUserId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var blockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var joinedGroupIds = repository.QueryJoinedGroupIds(actorUserId);
        var query = repository.QueryJoinedGroupPosts(joinedGroupIds, blockedUserIds);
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
        var groups = await repository.LoadGroupsAsync(groupIds, cancellationToken);
        var counts = await repository.LoadMemberCountsAsync(groupIds, cancellationToken);
        var roles = await repository.LoadRolesAsync(actorUserId, groupIds, cancellationToken);
        var posts = await postResponses.LoadResponsesAsync(page, actorUserId, cancellationToken);
        var items = posts.Zip(page, (post, entity) => new { Post = post, GroupId = entity.ContainerId })
            .Where(item => groups.ContainsKey(item.GroupId))
            .Select(item => new GroupFeedItemResponse(
                GroupsMapper.ToGroupResponse(
                    groups[item.GroupId],
                    counts.GetValueOrDefault(item.GroupId),
                    roles.GetValueOrDefault(item.GroupId)),
                item.Post))
            .ToList();
        return ApplicationResult<GroupFeedPageResponse>.Success(new GroupFeedPageResponse(
            items,
            candidates.Count > limit ? GroupCursor.Encode(page[^1].CreatedAtUtc, page[^1].Id) : null));
    }

    public async Task<ApplicationResult<PostResponse>> CreatePostAsync(
        Guid actorUserId,
        Guid groupId,
        CreatePostRequest request,
        CancellationToken cancellationToken = default)
    {
        if (await repository.FindActiveGroupAsync(groupId, cancellationToken) is null)
        {
            return ApplicationResult<PostResponse>.Failure(GroupErrors.NotFound);
        }

        return await postsUseCase.CreateGroupPostAsync(
            actorUserId,
            groupId,
            request.Content,
            request.MediaIds ?? [],
            cancellationToken,
            request.TextBackground);
    }

    public async Task<ApplicationResult<GroupCursorPageResponse<PostResponse>>> GetPostsAsync(
        Guid groupId,
        Guid? viewerUserId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var group = await repository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null ||
            !await groupPostAccessService.CanViewGroupAsync(group, viewerUserId, cancellationToken))
        {
            return ApplicationResult<GroupCursorPageResponse<PostResponse>>.Failure(GroupErrors.NotFound);
        }

        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        IReadOnlySet<Guid> blockedUserIds = viewerUserId is null
            ? new HashSet<Guid>()
            : (await relationshipQueries.GetAccessSnapshotAsync(viewerUserId.Value, cancellationToken)).BlockedUserIds;
        var query = repository.QueryGroupPosts(groupId, blockedUserIds);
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
        var items = await postResponses.LoadResponsesAsync(page, viewerUserId, cancellationToken);
        return ApplicationResult<GroupCursorPageResponse<PostResponse>>.Success(
            new GroupCursorPageResponse<PostResponse>(
                items,
                candidates.Count > limit ? GroupCursor.Encode(page[^1].CreatedAtUtc, page[^1].Id) : null));
    }

    public async Task<ApplicationResult> RemovePostAsync(
        Guid actorUserId,
        Guid groupId,
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        if (!await groupPostAccessService.CanModerateGroupAsync(actorUserId, groupId, cancellationToken))
        {
            return ApplicationResult.Failure(GroupErrors.Forbidden);
        }

        var post = await repository.FindGroupPostForModerationAsync(postId, groupId, cancellationToken);
        if (post is null)
        {
            return ApplicationResult.Failure(GroupErrors.NotFound);
        }

        var deleted = await postsUseCase.DeletePostForModerationAsync(postId, cancellationToken);
        return deleted;
    }
}
