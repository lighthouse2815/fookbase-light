using Fookbase.Api.Modules.Groups.Common;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupMembershipService(
    GroupsRepository groupsRepository,
    UserProfileRepository userProfileRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    GroupPostAccessService groupPostAccessService,
    NotificationService notificationService)
{
    public async Task<GroupJoinRequestResponse?> JoinAsync(
        Guid actorUserId,
        Guid groupId,
        CancellationToken cancellationToken = default)
    {
        var group = await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        if (await groupsRepository.HasMembershipAsync(groupId, actorUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALREADY_GROUP_MEMBER);
        }

        if (group.Privacy == GroupPrivacy.PUBLIC)
        {
            groupsRepository.AddGroupMember(new GroupMember(
                groupId,
                actorUserId,
                GroupMemberRole.MEMBER,
                DateTimeOffset.UtcNow));
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            return null;
        }

        if (await groupsRepository.HasPendingJoinRequestAsync(groupId, actorUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PENDING_GROUP_JOIN_REQUEST);
        }

        var joinRequest = new GroupJoinRequest(
            Guid.NewGuid(),
            groupId,
            actorUserId,
            DateTimeOffset.UtcNow);
        groupsRepository.AddGroupJoinRequest(joinRequest);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return GroupsMapper.ToJoinRequestResponse(joinRequest);
    }

    public async Task LeaveAsync(
        Guid actorUserId,
        Guid groupId,
        CancellationToken cancellationToken = default)
    {
        var membership = await groupsRepository.FindMembershipForUpdateAsync(groupId, actorUserId, cancellationToken);
        if (membership is null || await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken) is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        if (membership.Role == GroupMemberRole.OWNER)
        {
            throw new BusinessException(ErrorCode.GROUP_OWNER_CANNOT_LEAVE);
        }

        groupsRepository.RemoveGroupMember(membership);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<GroupCursorPageResponse<GroupMemberResponse>> GetMembersAsync(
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
        var query = groupsRepository.QueryGroupMembers(groupId);
        if (cursor is not null)
        {
            query = query.Where(member =>
                member.JoinedAtUtc < cursor.CreatedAtUtc ||
                (member.JoinedAtUtc == cursor.CreatedAtUtc &&
                 member.UserId.CompareTo(cursor.Id) < 0));
        }

        var candidates = await query
            .OrderByDescending(member => member.JoinedAtUtc)
            .ThenByDescending(member => member.UserId)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToList();
        var memberUserIds = page.Select(member => member.UserId).ToArray();
        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync(memberUserIds, cancellationToken);
        return new GroupCursorPageResponse<GroupMemberResponse>(
            page.Select(member =>
            {
                var profile = profiles.GetValueOrDefault(member.UserId);
                return GroupsMapper.ToMemberResponse(member, null, profile?.DisplayName, profile?.AvatarUrl);
            }).ToList(),
            candidates.Count > limit ? GroupCursor.Encode(page[^1].JoinedAtUtc, page[^1].UserId) : null);
    }

    public async Task<GroupMemberResponse> ChangeMemberRoleAsync(
        Guid actorUserId,
        Guid groupId,
        Guid targetUserId,
        ChangeGroupMemberRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        var targetRole = Enum.Parse<GroupMemberRole>(request.Role, true);

        var group = await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        var actor = await groupsRepository.FindMembershipForUpdateAsync(groupId, actorUserId, cancellationToken);
        var target = await groupsRepository.FindMembershipForUpdateAsync(groupId, targetUserId, cancellationToken);
        if (actor?.Role != GroupMemberRole.OWNER || target is null)
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        if (target.Role == GroupMemberRole.OWNER && targetUserId == actorUserId &&
            targetRole != GroupMemberRole.OWNER)
        {
            throw new BusinessException(ErrorCode.GROUP_OWNER_CANNOT_DEMOTE);
        }

        if (targetRole == GroupMemberRole.OWNER)
        {
            if (targetUserId == actorUserId)
            {
                return GroupsMapper.ToMemberResponse(target);
            }

            actor.ChangeRole(GroupMemberRole.ADMIN);
            target.ChangeRole(GroupMemberRole.OWNER);
            group.TransferOwnership(targetUserId, DateTimeOffset.UtcNow);
        }
        else
        {
            target.ChangeRole(targetRole);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return GroupsMapper.ToMemberResponse(target);
    }

    public async Task RemoveMemberAsync(
        Guid actorUserId,
        Guid groupId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        var actor = await groupsRepository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken);
        var target = await groupsRepository.FindMembershipForUpdateAsync(groupId, targetUserId, cancellationToken);
        if (target is null || await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken) is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        if (target.UserId == actorUserId)
        {
            throw new BusinessException(ErrorCode.USE_GROUP_LEAVE);
        }

        var allowed = actor == GroupMemberRole.OWNER
            ? target.Role != GroupMemberRole.OWNER
            : actor == GroupMemberRole.ADMIN && target.Role == GroupMemberRole.MEMBER;
        if (!allowed)
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        groupsRepository.RemoveGroupMember(target);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<GroupCursorPageResponse<GroupJoinRequestResponse>> GetJoinRequestsAsync(
        Guid actorUserId,
        Guid groupId,
        GroupPageRequest request,
        CancellationToken cancellationToken = default)
    {
        var cursorValue = request.Cursor;
        var limit = request.Limit;

        if (!await groupPostAccessService.CanModerateGroupAsync(actorUserId, groupId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var query = groupsRepository.QueryPendingJoinRequests(groupId);
        if (cursor is not null)
        {
            query = query.Where(request =>
                request.CreatedAtUtc < cursor.CreatedAtUtc ||
                (request.CreatedAtUtc == cursor.CreatedAtUtc &&
                 request.Id.CompareTo(cursor.Id) < 0));
        }

        var candidates = await query
            .OrderByDescending(request => request.CreatedAtUtc)
            .ThenByDescending(request => request.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToList();
        return new GroupCursorPageResponse<GroupJoinRequestResponse>(
            page.Select(GroupsMapper.ToJoinRequestResponse).ToList(),
            candidates.Count > limit ? GroupCursor.Encode(page[^1].CreatedAtUtc, page[^1].Id) : null);
    }

    public async Task<GroupJoinRequestResponse> ApproveJoinRequestAsync(
        Guid actorUserId,
        Guid groupId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        if (!await groupPostAccessService.CanModerateGroupAsync(actorUserId, groupId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        var request = await groupsRepository.FindJoinRequestForUpdateAsync(requestId, groupId, cancellationToken);
        if (request is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        if (await groupsRepository.HasMembershipAsync(groupId, request.RequesterUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALREADY_GROUP_MEMBER);
        }

        var now = DateTimeOffset.UtcNow;
        request.Approve(actorUserId, now);
        groupsRepository.AddGroupMember(new GroupMember(
            groupId,
            request.RequesterUserId,
            GroupMemberRole.MEMBER,
            now));
        var notification = await notificationService.QueueAsync(
            request.RequesterUserId,
            actorUserId,
            NotificationType.GROUP_JOIN_APPROVED,
            NotificationEntityType.GROUP_JOIN_REQUEST,
            request.Id,
            cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        return GroupsMapper.ToJoinRequestResponse(request);
    }

    public async Task<GroupJoinRequestResponse> DeclineJoinRequestAsync(
        Guid actorUserId,
        Guid groupId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        if (!await groupPostAccessService.CanModerateGroupAsync(actorUserId, groupId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        var request = await groupsRepository.FindJoinRequestForUpdateAsync(requestId, groupId, cancellationToken);
        if (request is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        request.Decline(actorUserId, DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return GroupsMapper.ToJoinRequestResponse(request);
    }

}
