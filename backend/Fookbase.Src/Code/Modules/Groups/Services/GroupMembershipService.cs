using Fookbase.Api.Modules.Groups.Common;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Users.Common;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Groups.Common.GroupErrors;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupMembershipService(
    GroupsRepository repository,
    FookbaseUnitOfWork unitOfWork,
    GroupPostAccessService groupPostAccessService,
    NotificationService notificationService,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<GroupJoinRequestResponse?>> JoinAsync(
        Guid actorUserId,
        Guid groupId,
        CancellationToken cancellationToken = default)
    {
        var group = await repository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            return ApplicationResult<GroupJoinRequestResponse?>.Failure(GroupErrors.NotFound);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        if (await repository.HasMembershipAsync(groupId, actorUserId, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return Failure<GroupJoinRequestResponse?>(
                "already_group_member",
                "The user is already a group member.",
                ApplicationErrorType.CONFLICT);
        }

        if (group.Privacy == GroupPrivacy.PUBLIC)
        {
            repository.AddGroupMember(new GroupMember(
                groupId,
                actorUserId,
                GroupMemberRole.MEMBER,
                timeProvider.GetUtcNow()));
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ApplicationResult<GroupJoinRequestResponse?>.Success(null);
        }

        if (await repository.HasPendingJoinRequestAsync(groupId, actorUserId, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return Failure<GroupJoinRequestResponse?>(
                "pending_group_join_request",
                "A pending join request already exists.",
                ApplicationErrorType.CONFLICT);
        }

        var joinRequest = new GroupJoinRequest(
            Guid.NewGuid(),
            groupId,
            actorUserId,
            timeProvider.GetUtcNow());
        repository.AddGroupJoinRequest(joinRequest);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult<GroupJoinRequestResponse?>.Success(GroupsMapper.ToJoinRequestResponse(joinRequest));
    }

    public async Task<ApplicationResult> LeaveAsync(
        Guid actorUserId,
        Guid groupId,
        CancellationToken cancellationToken = default)
    {
        var membership = await repository.FindMembershipForUpdateAsync(groupId, actorUserId, cancellationToken);
        if (membership is null || await repository.FindActiveGroupAsync(groupId, cancellationToken) is null)
        {
            return ApplicationResult.Failure(GroupErrors.NotFound);
        }

        if (membership.Role == GroupMemberRole.OWNER)
        {
            return Failure(
                "owner_cannot_leave",
                "Transfer ownership or delete the group before leaving.",
                ApplicationErrorType.CONFLICT);
        }

        repository.RemoveGroupMember(membership);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult<GroupCursorPageResponse<GroupMemberResponse>>> GetMembersAsync(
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
            return ApplicationResult<GroupCursorPageResponse<GroupMemberResponse>>.Failure(GroupErrors.NotFound);
        }

        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var query = repository.QueryGroupMembers(groupId);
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
        var profiles = memberUserIds.Length == 0
            ? new Dictionary<Guid, GroupMemberProfile>()
            : await repository.QueryProfiles(memberUserIds)
                .Select(profile => new GroupMemberProfile(
                    profile.UserId,
                    PublicProfileHandle.From(profile.User.UserName),
                    profile.DisplayName,
                    UserProfileRoutes.AvatarUrl(profile.UserId, profile.AvatarMediaId)))
                .ToDictionaryAsync(profile => profile.UserId, cancellationToken);
        return ApplicationResult<GroupCursorPageResponse<GroupMemberResponse>>.Success(
            new GroupCursorPageResponse<GroupMemberResponse>(
                page.Select(member =>
                {
                    var profile = profiles.GetValueOrDefault(member.UserId);
                    return GroupsMapper.ToMemberResponse(member, profile?.Username, profile?.DisplayName, profile?.AvatarUrl);
                }).ToList(),
                candidates.Count > limit ? GroupCursor.Encode(page[^1].JoinedAtUtc, page[^1].UserId) : null));
    }

    public async Task<ApplicationResult<GroupMemberResponse>> ChangeMemberRoleAsync(
        Guid actorUserId,
        Guid groupId,
        Guid targetUserId,
        ChangeGroupMemberRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        var targetRole = Enum.Parse<GroupMemberRole>(request.Role, true);

        var group = await repository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            return ApplicationResult<GroupMemberResponse>.Failure(GroupErrors.NotFound);
        }

        var actor = await repository.FindMembershipForUpdateAsync(groupId, actorUserId, cancellationToken);
        var target = await repository.FindMembershipForUpdateAsync(groupId, targetUserId, cancellationToken);
        if (actor?.Role != GroupMemberRole.OWNER || target is null)
        {
            return ApplicationResult<GroupMemberResponse>.Failure(GroupErrors.Forbidden);
        }

        if (target.Role == GroupMemberRole.OWNER && targetUserId == actorUserId &&
            targetRole != GroupMemberRole.OWNER)
        {
            return Failure<GroupMemberResponse>(
                "owner_cannot_demote",
                "Transfer ownership before changing the current owner's role.",
                ApplicationErrorType.CONFLICT);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        if (targetRole == GroupMemberRole.OWNER)
        {
            if (targetUserId == actorUserId)
            {
                await transaction.RollbackAsync(cancellationToken);
                return ApplicationResult<GroupMemberResponse>.Success(GroupsMapper.ToMemberResponse(target));
            }

            actor.ChangeRole(GroupMemberRole.ADMIN);
            target.ChangeRole(GroupMemberRole.OWNER);
            group.TransferOwnership(targetUserId, timeProvider.GetUtcNow());
        }
        else
        {
            target.ChangeRole(targetRole);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult<GroupMemberResponse>.Success(GroupsMapper.ToMemberResponse(target));
    }

    public async Task<ApplicationResult> RemoveMemberAsync(
        Guid actorUserId,
        Guid groupId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        var actor = await repository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken);
        var target = await repository.FindMembershipForUpdateAsync(groupId, targetUserId, cancellationToken);
        if (target is null || await repository.FindActiveGroupAsync(groupId, cancellationToken) is null)
        {
            return ApplicationResult.Failure(GroupErrors.NotFound);
        }

        if (target.UserId == actorUserId)
        {
            return Failure(
                "use_group_leave",
                "Use the leave endpoint to remove yourself from a group.",
                ApplicationErrorType.VALIDATION);
        }

        var allowed = actor == GroupMemberRole.OWNER
            ? target.Role != GroupMemberRole.OWNER
            : actor == GroupMemberRole.ADMIN && target.Role == GroupMemberRole.MEMBER;
        if (!allowed)
        {
            return ApplicationResult.Failure(GroupErrors.Forbidden);
        }

        repository.RemoveGroupMember(target);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult<GroupCursorPageResponse<GroupJoinRequestResponse>>> GetJoinRequestsAsync(
        Guid actorUserId,
        Guid groupId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (!await groupPostAccessService.CanModerateGroupAsync(actorUserId, groupId, cancellationToken))
        {
            return ApplicationResult<GroupCursorPageResponse<GroupJoinRequestResponse>>.Failure(GroupErrors.Forbidden);
        }

        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var query = repository.QueryPendingJoinRequests(groupId);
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
        return ApplicationResult<GroupCursorPageResponse<GroupJoinRequestResponse>>.Success(
            new GroupCursorPageResponse<GroupJoinRequestResponse>(
                page.Select(GroupsMapper.ToJoinRequestResponse).ToList(),
                candidates.Count > limit ? GroupCursor.Encode(page[^1].CreatedAtUtc, page[^1].Id) : null));
    }

    public async Task<ApplicationResult<GroupJoinRequestResponse>> ApproveJoinRequestAsync(
        Guid actorUserId,
        Guid groupId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        if (!await groupPostAccessService.CanModerateGroupAsync(actorUserId, groupId, cancellationToken))
        {
            return ApplicationResult<GroupJoinRequestResponse>.Failure(GroupErrors.Forbidden);
        }

        var request = await repository.FindJoinRequestForUpdateAsync(requestId, groupId, cancellationToken);
        if (request is null)
        {
            return ApplicationResult<GroupJoinRequestResponse>.Failure(GroupErrors.NotFound);
        }

        if (await repository.HasMembershipAsync(groupId, request.RequesterUserId, cancellationToken))
        {
            return Failure<GroupJoinRequestResponse>(
                "already_group_member",
                "The requester is already a group member.",
                ApplicationErrorType.CONFLICT);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        request.Approve(actorUserId, now);
        repository.AddGroupMember(new GroupMember(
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
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        return ApplicationResult<GroupJoinRequestResponse>.Success(GroupsMapper.ToJoinRequestResponse(request));
    }

    public async Task<ApplicationResult<GroupJoinRequestResponse>> DeclineJoinRequestAsync(
        Guid actorUserId,
        Guid groupId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        if (!await groupPostAccessService.CanModerateGroupAsync(actorUserId, groupId, cancellationToken))
        {
            return ApplicationResult<GroupJoinRequestResponse>.Failure(GroupErrors.Forbidden);
        }

        var request = await repository.FindJoinRequestForUpdateAsync(requestId, groupId, cancellationToken);
        if (request is null)
        {
            return ApplicationResult<GroupJoinRequestResponse>.Failure(GroupErrors.NotFound);
        }

        request.Decline(actorUserId, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<GroupJoinRequestResponse>.Success(GroupsMapper.ToJoinRequestResponse(request));
    }

    private sealed record GroupMemberProfile(Guid UserId, string Username, string DisplayName, string? AvatarUrl);
}
