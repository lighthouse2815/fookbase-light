using Fookbase.Api.Modules.Groups.Common;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Groups.Common.GroupErrors;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupInvitationsService(
    GroupsRepository repository,
    FookbaseUnitOfWork unitOfWork,
    NotificationService notificationService,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<GroupCursorPageResponse<GroupInviteResponse>>> GetMyInvitesAsync(
        Guid actorUserId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var query =
            from invite in repository.QueryGroupInvites()
            join itemGroup in repository.QueryGroups() on invite.GroupId equals itemGroup.Id
            where invite.InviteeUserId == actorUserId &&
                  invite.Status == GroupInviteStatus.PENDING &&
                  itemGroup.DeletedAtUtc == null
            select new { Invite = invite, Group = itemGroup };
        if (cursor is not null)
        {
            query = query.Where(item =>
                item.Invite.CreatedAtUtc < cursor.CreatedAtUtc ||
                (item.Invite.CreatedAtUtc == cursor.CreatedAtUtc &&
                 item.Invite.Id.CompareTo(cursor.Id) < 0));
        }

        var candidates = await query
            .OrderByDescending(item => item.Invite.CreatedAtUtc)
            .ThenByDescending(item => item.Invite.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToList();
        var counts = await repository.LoadMemberCountsAsync(page.Select(item => item.Group.Id), cancellationToken);
        return ApplicationResult<GroupCursorPageResponse<GroupInviteResponse>>.Success(
            new GroupCursorPageResponse<GroupInviteResponse>(
                page.Select(item => GroupsMapper.ToInviteResponse(
                    item.Invite,
                    GroupsMapper.ToGroupResponse(item.Group, counts.GetValueOrDefault(item.Group.Id), null))).ToList(),
                candidates.Count > limit ? GroupCursor.Encode(page[^1].Invite.CreatedAtUtc, page[^1].Invite.Id) : null));
    }

    public async Task<ApplicationResult<GroupInviteResponse>> InviteAsync(
        Guid actorUserId,
        Guid groupId,
        CreateGroupInviteRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.UserId == actorUserId)
        {
            return Failure<GroupInviteResponse>(
                "invalid_group_invitee",
                "You cannot invite yourself.",
                ApplicationErrorType.VALIDATION);
        }

        var group = await repository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            return ApplicationResult<GroupInviteResponse>.Failure(GroupErrors.NotFound);
        }

        if (await repository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken) is null)
        {
            return ApplicationResult<GroupInviteResponse>.Failure(GroupErrors.Forbidden);
        }

        if (!await repository.UserExistsAsync(request.UserId, cancellationToken))
        {
            return Failure<GroupInviteResponse>(
                "group_invitee_not_found",
                "The invited user does not exist.",
                ApplicationErrorType.NOT_FOUND);
        }

        if (await repository.HasMembershipAsync(groupId, request.UserId, cancellationToken))
        {
            return Failure<GroupInviteResponse>(
                "already_group_member",
                "The invited user is already a group member.",
                ApplicationErrorType.CONFLICT);
        }

        if (await repository.HasPendingInvitationAsync(groupId, request.UserId, cancellationToken))
        {
            return Failure<GroupInviteResponse>(
                "pending_group_invite",
                "A pending group invite already exists.",
                ApplicationErrorType.CONFLICT);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var invite = new GroupInvite(
            Guid.NewGuid(),
            groupId,
            actorUserId,
            request.UserId,
            timeProvider.GetUtcNow());
        repository.AddGroupInvite(invite);
        var notification = await notificationService.QueueAsync(
            request.UserId,
            actorUserId,
            NotificationType.GROUP_INVITE,
            NotificationEntityType.GROUP_INVITE,
            invite.Id,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        return ApplicationResult<GroupInviteResponse>.Success(GroupsMapper.ToInviteResponse(invite));
    }

    public async Task<ApplicationResult<GroupInviteResponse>> AcceptInviteAsync(
        Guid actorUserId,
        Guid groupId,
        Guid inviteId,
        CancellationToken cancellationToken = default) =>
        await RespondToInviteAsync(actorUserId, groupId, inviteId, true, cancellationToken);

    public async Task<ApplicationResult<GroupInviteResponse>> DeclineInviteAsync(
        Guid actorUserId,
        Guid groupId,
        Guid inviteId,
        CancellationToken cancellationToken = default) =>
        await RespondToInviteAsync(actorUserId, groupId, inviteId, false, cancellationToken);

    private async Task<ApplicationResult<GroupInviteResponse>> RespondToInviteAsync(
        Guid actorUserId,
        Guid groupId,
        Guid inviteId,
        bool accept,
        CancellationToken cancellationToken)
    {
        var invite = await repository.FindInviteForUpdateAsync(inviteId, groupId, actorUserId, cancellationToken);
        if (invite is null || await repository.FindActiveGroupAsync(groupId, cancellationToken) is null)
        {
            return ApplicationResult<GroupInviteResponse>.Failure(GroupErrors.NotFound);
        }

        if (accept && await repository.HasMembershipAsync(groupId, actorUserId, cancellationToken))
        {
            return Failure<GroupInviteResponse>(
                "already_group_member",
                "The invitee is already a group member.",
                ApplicationErrorType.CONFLICT);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (accept)
        {
            invite.Accept(now);
            repository.AddGroupMember(new GroupMember(
                groupId,
                actorUserId,
                GroupMemberRole.MEMBER,
                now));
        }
        else
        {
            invite.Decline(now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult<GroupInviteResponse>.Success(GroupsMapper.ToInviteResponse(invite));
    }
}
