using Fookbase.Api.Modules.Groups.Common;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupsService(
    GroupsRepository repository,
    FookbaseUnitOfWork unitOfWork,
    GroupPostAccessService groupPostAccessService,
    MediaService mediaService,
    PostsService postsService,
    PostMetadataService postMetadataService,
    TimeProvider timeProvider)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 50;

    public async Task<ApplicationResult<GroupResponse>> CreateAsync(
        Guid actorUserId,
        CreateGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var privacy = Enum.Parse<GroupPrivacy>(request.Privacy, true);

        var now = timeProvider.GetUtcNow();
        var group = new Group(
            Guid.NewGuid(),
            request.Name,
            request.Description,
            privacy,
            actorUserId,
            now);
        var owner = new GroupMember(group.Id, actorUserId, GroupMemberRole.OWNER, now);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await repository.InsertAsync(group, cancellationToken: cancellationToken);
        repository.AddGroupMember(owner);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult<GroupResponse>.Success(GroupsMapper.ToGroupResponse(group, 1, owner.Role));
    }

    public async Task<ApplicationResult<GroupResponse>> GetAsync(
        Guid groupId,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var group = await repository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null ||
            !await groupPostAccessService.CanViewGroupAsync(group, viewerUserId, cancellationToken))
        {
            return ApplicationResult<GroupResponse>.Failure(GroupErrors.NotFound);
        }

        var memberCount = await repository.CountMembersAsync(groupId, cancellationToken);
        var viewerRole = viewerUserId is null
            ? null
            : await repository.GetMemberRoleAsync(groupId, viewerUserId.Value, cancellationToken);
        return ApplicationResult<GroupResponse>.Success(GroupsMapper.ToGroupResponse(group, memberCount, viewerRole));
    }

    public async Task<ApplicationResult<GroupCursorPageResponse<GroupResponse>>> GetMineAsync(
        Guid actorUserId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var query =
            from membership in repository.QueryGroupMembers()
            join itemGroup in repository.QueryGroups() on membership.GroupId equals itemGroup.Id
            where membership.UserId == actorUserId && itemGroup.DeletedAtUtc == null
            select new { Group = itemGroup, membership.Role };
        if (cursor is not null)
        {
            query = query.Where(item =>
                item.Group.CreatedAtUtc < cursor.CreatedAtUtc ||
                (item.Group.CreatedAtUtc == cursor.CreatedAtUtc &&
                 item.Group.Id.CompareTo(cursor.Id) < 0));
        }

        var candidates = await query
            .OrderByDescending(item => item.Group.CreatedAtUtc)
            .ThenByDescending(item => item.Group.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToList();
        var counts = await repository.LoadMemberCountsAsync(page.Select(item => item.Group.Id), cancellationToken);
        return ApplicationResult<GroupCursorPageResponse<GroupResponse>>.Success(
            new GroupCursorPageResponse<GroupResponse>(
                page.Select(item => GroupsMapper.ToGroupResponse(
                    item.Group,
                    counts.GetValueOrDefault(item.Group.Id),
                    item.Role)).ToList(),
                candidates.Count > limit ? GroupCursor.Encode(page[^1].Group.CreatedAtUtc, page[^1].Group.Id) : null));
    }

    public async Task<ApplicationResult<GroupCursorPageResponse<GroupResponse>>> DiscoverAsync(
        string? queryText,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var normalizedQuery = queryText?.Trim().ToLowerInvariant();
        var query = repository.QueryGroups().Where(group =>
            group.DeletedAtUtc == null && group.Privacy == GroupPrivacy.PUBLIC);
        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            query = query.Where(group =>
                group.Name.ToLower().Contains(normalizedQuery) ||
                (group.Description != null && group.Description.ToLower().Contains(normalizedQuery)));
        }

        if (cursor is not null)
        {
            query = query.Where(group =>
                group.CreatedAtUtc < cursor.CreatedAtUtc ||
                (group.CreatedAtUtc == cursor.CreatedAtUtc &&
                 group.Id.CompareTo(cursor.Id) < 0));
        }

        var candidates = await query
            .OrderByDescending(group => group.CreatedAtUtc)
            .ThenByDescending(group => group.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToList();
        var counts = await repository.LoadMemberCountsAsync(page.Select(group => group.Id), cancellationToken);
        return ApplicationResult<GroupCursorPageResponse<GroupResponse>>.Success(
            new GroupCursorPageResponse<GroupResponse>(
                page.Select(group => GroupsMapper.ToGroupResponse(group, counts.GetValueOrDefault(group.Id), null))
                    .ToList(),
                candidates.Count > limit ? GroupCursor.Encode(page[^1].CreatedAtUtc, page[^1].Id) : null));
    }

    public async Task<ApplicationResult<GroupResponse>> UpdateAsync(
        Guid actorUserId,
        Guid groupId,
        UpdateGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var group = await repository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            return ApplicationResult<GroupResponse>.Failure(GroupErrors.NotFound);
        }

        var actorRole = await repository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken);
        if (!CanManageGroup(actorRole))
        {
            return ApplicationResult<GroupResponse>.Failure(GroupErrors.Forbidden);
        }

        var privacy = Enum.Parse<GroupPrivacy>(request.Privacy, true);

        var coverChanged = !request.RemoveCover && request.CoverMediaId is { } requestedCoverMediaId &&
            requestedCoverMediaId != group.CoverMediaId;
        var desiredCoverMediaId = request.RemoveCover ? null : request.CoverMediaId ?? group.CoverMediaId;
        if (request.CoverMediaId is not null)
        {
            var media = await mediaService.ValidateGroupCoverImageAsync(
                actorUserId,
                request.CoverMediaId.Value,
                cancellationToken);
            if (!media.Succeeded)
            {
                return ApplicationResult<GroupResponse>.Failure(media.Error!);
            }
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        group.Update(request.Name, request.Description, privacy, timeProvider.GetUtcNow());
        group.SetCover(desiredCoverMediaId, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (coverChanged)
        {
            var post = await postsService.CreatePostInContainerCoreAsync(
                actorUserId,
                Post.CoverUpdatedPostContent,
                PostPrivacy.PUBLIC,
                PostContainerType.GROUP,
                group.Id,
                [request.CoverMediaId!.Value],
                cancellationToken,
                addToTimelinePhotos: false);
            if (!post.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ApplicationResult<GroupResponse>.Failure(new ApplicationError(
                    "group_cover_post_failed",
                    "Could not create the group cover update post.",
                    ApplicationErrorType.CONFLICT));
            }

            await postMetadataService.SynchronizeAsync(
                post.Value!.Id,
                actorUserId,
                cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);

        var count = await repository.CountMembersAsync(groupId, cancellationToken);
        return ApplicationResult<GroupResponse>.Success(GroupsMapper.ToGroupResponse(group, count, actorRole));
    }

    public async Task<ApplicationResult> DeleteAsync(
        Guid actorUserId,
        Guid groupId,
        CancellationToken cancellationToken = default)
    {
        var group = await repository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            return ApplicationResult.Failure(GroupErrors.NotFound);
        }

        if (await repository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken) != GroupMemberRole.OWNER)
        {
            return ApplicationResult.Failure(GroupErrors.Forbidden);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        group.Delete(timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult<Guid>> GetCoverMediaIdAsync(
        Guid groupId,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var group = await repository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group?.CoverMediaId is null ||
            !await groupPostAccessService.CanViewGroupAsync(group, viewerUserId, cancellationToken))
        {
            return ApplicationResult<Guid>.Failure(GroupErrors.NotFound);
        }

        return ApplicationResult<Guid>.Success(group.CoverMediaId.Value);
    }

    private static bool CanManageGroup(GroupMemberRole? role) =>
        role is GroupMemberRole.OWNER or GroupMemberRole.ADMIN;
}
