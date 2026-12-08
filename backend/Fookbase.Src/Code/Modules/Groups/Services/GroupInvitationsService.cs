using Fookbase.Api.Modules.Groups.Common;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.DTOs.Requests;
using Fookbase.Api.Modules.Groups.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Groups.Mappers;
using Fookbase.Api.Modules.Groups.Repositories;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Services;

public sealed class GroupInvitationsService(
    GroupsRepository groupsRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    NotificationService notificationService)
{
    public async Task<GroupCursorPageResponse<GroupInviteResponse>> GetMyInvitesAsync(
        Guid actorUserId,
        GroupPageRequest request,
        CancellationToken cancellationToken = default)
    {
        var cursorValue = request.Cursor;
        var limit = request.Limit;

        var cursor = GroupCursor.DecodeOrNull(cursorValue);
        var query =
            from invite in groupsRepository.QueryGroupInvites()
            join itemGroup in groupsRepository.QueryGroups() on invite.GroupId equals itemGroup.Id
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
        return new GroupCursorPageResponse<GroupInviteResponse>(
            page.Select(item => GroupsMapper.ToInviteResponse(
                item.Invite,
                GroupsMapper.ToGroupResponse(item.Group, item.Group.MemberCount, null))).ToList(),
            candidates.Count > limit ? GroupCursor.Encode(page[^1].Invite.CreatedAtUtc, page[^1].Invite.Id) : null);
    }

    public async Task<GroupInviteResponse> InviteAsync(
        Guid actorUserId,
        Guid groupId,
        CreateGroupInviteRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.UserId == actorUserId)
        {
            throw new BusinessException(ErrorCode.INVALID_GROUP_INVITEE);
        }

        var group = await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken);
        if (group is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        if (await groupsRepository.GetMemberRoleAsync(groupId, actorUserId, cancellationToken) is null)
        {
            throw new BusinessException(ErrorCode.GROUP_FORBIDDEN);
        }

        if (!await groupsRepository.UserExistsAsync(request.UserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.GROUP_INVITEE_NOT_FOUND);
        }

        if (await groupsRepository.HasMembershipAsync(groupId, request.UserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALREADY_GROUP_MEMBER);
        }

        if (await groupsRepository.HasPendingInvitationAsync(groupId, request.UserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PENDING_GROUP_INVITE);
        }

        var invite = new GroupInvite(
            Guid.NewGuid(),
            groupId,
            actorUserId,
            request.UserId,
            DateTimeOffset.UtcNow);
        groupsRepository.AddGroupInvite(invite);
        var notification = await notificationService.QueueAsync(
            request.UserId,
            actorUserId,
            NotificationType.GROUP_INVITE,
            NotificationEntityType.GROUP_INVITE,
            invite.Id,
            cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        return GroupsMapper.ToInviteResponse(invite);
    }

    public async Task<GroupInviteResponse> AcceptInviteAsync(
        Guid actorUserId,
        Guid groupId,
        Guid inviteId,
        CancellationToken cancellationToken = default) =>
        await RespondToInviteAsync(actorUserId, groupId, inviteId, true, cancellationToken);

    public async Task<GroupInviteResponse> DeclineInviteAsync(
        Guid actorUserId,
        Guid groupId,
        Guid inviteId,
        CancellationToken cancellationToken = default) =>
        await RespondToInviteAsync(actorUserId, groupId, inviteId, false, cancellationToken);

    private async Task<GroupInviteResponse> RespondToInviteAsync(
        Guid actorUserId,
        Guid groupId,
        Guid inviteId,
        bool accept,
        CancellationToken cancellationToken)
    {
        var invite = await groupsRepository.FindInviteForUpdateAsync(inviteId, groupId, actorUserId, cancellationToken);
        if (invite is null || await groupsRepository.FindActiveGroupAsync(groupId, cancellationToken) is null)
        {
            throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
        }

        if (accept && await groupsRepository.HasMembershipAsync(groupId, actorUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALREADY_GROUP_MEMBER);
        }

        var now = DateTimeOffset.UtcNow;
        if (accept)
        {
            invite.Accept(now);
            groupsRepository.AddGroupMember(new GroupMember(
                groupId,
                actorUserId,
                GroupMemberRole.MEMBER,
                now));
        }
        else
        {
            invite.Decline(now);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return GroupsMapper.ToInviteResponse(invite);
    }
}
