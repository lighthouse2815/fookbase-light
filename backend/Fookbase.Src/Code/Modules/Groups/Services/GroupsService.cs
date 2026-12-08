using Fookbase.Api.Modules.Groups.Common;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupsService(
    GroupsRepository groupsRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    GroupPostAccessService groupPostAccessService,
    MediaService mediaService,
    MediaReadService mediaReadService,
    PostsService postsService)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 50;

    public async Task<GroupResponse> CreateAsync(
        Guid actorUserId,
        CreateGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var privacy = Enum.Parse<GroupPrivacy>(request.Privacy, true);

        var now = DateTimeOffset.UtcNow;
        var group = new Group(
            Guid.NewGuid(),
            request.Name,
            request.Description,
            privacy,
            actorUserId,
            now);
        var owner = new GroupMember(group.Id, actorUserId, GroupMemberRole.OWNER, now);
        await groupsRepository.InsertAsync(group, cancellationToken: cancellationToken);
        groupsRepository.AddGroupMember(owner);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return GroupsMapper.ToGroupResponse(group, 1, owner.Role);
    }

    public async Task<GroupResponse> GetAsync(
        Guid groupId,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var group = await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null ||
            !await groupPostAccessService.CanViewGroupAsync(group, viewerUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        var viewerRole = viewerUserId is null
            ? null
            : await groupsRepository.GetMemberRoleAsync(groupId, viewerUserId.Value, cancellationToken);
        return GroupsMapper.ToGroupResponse(group, group.MemberCount, viewerRole);
    }

    public async Task<GroupCursorPageResponse<GroupResponse>> GetMineAsync(
        Guid actorUserId,
        GroupPageRequest request,
        CancellationToken cancellationToken = default)
    {
        var cursorValue = request.Cursor;
        var limit = request.Limit;

        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var query =
            from membership in groupsRepository.QueryGroupMembers()
            join itemGroup in groupsRepository.QueryGroups() on membership.GroupId equals itemGroup.Id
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
        return new GroupCursorPageResponse<GroupResponse>(
            page.Select(item => GroupsMapper.ToGroupResponse(
                item.Group,
                item.Group.MemberCount,
                item.Role)).ToList(),
            candidates.Count > limit ? GroupCursor.Encode(page[^1].Group.CreatedAtUtc, page[^1].Group.Id) : null);
    }

    public async Task<GroupCursorPageResponse<GroupResponse>> DiscoverAsync(
        Guid? viewerUserId,
        string? queryText,
        GroupPageRequest request,
        CancellationToken cancellationToken = default)
    {
        var cursorValue = request.Cursor;
        var limit = request.Limit;

        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var normalizedQuery = queryText?.Trim().ToLowerInvariant();
        var query = groupsRepository.QueryGroups().Where(group =>
            group.DeletedAtUtc == null && group.Privacy == GroupPrivacy.PUBLIC);
        if (viewerUserId is { } userId)
        {
            var memberships = groupsRepository.QueryGroupMembers().Where(member => member.UserId == userId);
            query = query.Where(group => !memberships.Any(member => member.GroupId == group.Id));
        }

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
        return new GroupCursorPageResponse<GroupResponse>(
            page.Select(group => GroupsMapper.ToGroupResponse(group, group.MemberCount, null))
                .ToList(),
            candidates.Count > limit ? GroupCursor.Encode(page[^1].CreatedAtUtc, page[^1].Id) : null);
    }

    public async Task<GroupResponse> UpdateAsync(
        Guid actorUserId,
        Guid groupId,
        UpdateGroupRequest request,
        CancellationToken cancellationToken = default)
    {
        var group = await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        var actorRole = await groupsRepository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken);
        if (!CanManageGroup(actorRole))
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        var privacy = Enum.Parse<GroupPrivacy>(request.Privacy, true);

        var coverChanged = !request.RemoveCover && request.CoverMediaId is { } requestedCoverMediaId &&
            requestedCoverMediaId != group.CoverMediaId;
        var desiredCoverMediaId = request.RemoveCover ? null : request.CoverMediaId ?? group.CoverMediaId;
        if (request.CoverMediaId is not null)
        {
            await mediaService.ValidateGroupCoverImageAsync(
                actorUserId,
                request.CoverMediaId.Value,
                cancellationToken);
        }

        await using var transaction = coverChanged
            ? await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken)
            : null;
        group.Update(request.Name, request.Description, privacy, DateTimeOffset.UtcNow);
        group.SetCover(desiredCoverMediaId, DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
        {
            await postsService.CreateImageUpdatePostAsync(
                actorUserId,
                Post.CoverUpdatedPostContent,
                PostPrivacy.PUBLIC,
                PostContainerType.GROUP,
                group.Id,
                request.CoverMediaId!.Value,
                cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return GroupsMapper.ToGroupResponse(group, group.MemberCount, actorRole);
    }

    public async Task DeleteAsync(
        Guid actorUserId,
        Guid groupId,
        CancellationToken cancellationToken = default)
    {
        var group = await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        if (await groupsRepository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken) != GroupMemberRole.OWNER)
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        group.Delete(DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<MediaReadUrlResponse> GetCoverAsync(
        Guid groupId,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var group = await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group?.CoverMediaId is null ||
            !await groupPostAccessService.CanViewGroupAsync(group, viewerUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        return await mediaReadService.FindReadUrlAsync(group.CoverMediaId.Value, cancellationToken)
            ?? throw new BusinessException(ErrorCode.NOT_FOUND);
    }

    private static bool CanManageGroup(GroupMemberRole? role) =>
        role is GroupMemberRole.OWNER or GroupMemberRole.ADMIN;
}
