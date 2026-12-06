using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.DTOs.Requests;
using Fookbase.Api.Modules.Pages.DTOs.Responses;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Pages.Mappers;
using Fookbase.Api.Modules.Pages.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Pages.Common.PagePagination;

namespace Fookbase.Api.Modules.Pages.Services;

public sealed class PageMembershipService(
    PagesRepository pagesRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    PagePostAccessService pagePostAccessService,
    NotificationService notificationService)
{
    public async Task<PageCursorPageResponse<PageMemberResponse>> GetMembersAsync(Guid actorUserId, Guid pageId,
        string? cursor, int limit, CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit);
        var (joinedAtUtc, id) = DecodeTimelineCursor(cursor);

        if (!await pagePostAccessService.IsMemberAsync(pageId, actorUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        var query = pagesRepository.QueryPageMembers(pageId);
        if (joinedAtUtc is not null)
        {
            query = query.Where(member => member.JoinedAtUtc < joinedAtUtc ||
                member.JoinedAtUtc == joinedAtUtc && member.UserId.CompareTo(id!.Value) < 0);
        }

        var rows = await (from member in query
                          join profile in pagesRepository.QueryUserProfiles() on member.UserId equals profile.UserId
                          orderby member.JoinedAtUtc descending, member.UserId descending
                          select new PageMemberResponse(
                              member.UserId, string.Empty, profile.DisplayName,
                              PagesMapper.RoleName(member.Role), member.JoinedAtUtc))
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var items = rows.Take(limit).ToList();
        var next = rows.Count > limit ? EncodeTimelineCursor(items[^1].JoinedAtUtc, items[^1].UserId) : null;
        return new PageCursorPageResponse<PageMemberResponse>(items, next);
    }

    public async Task<PageRoleInvitationResponse> InviteAsync(Guid actorUserId, Guid pageId,
        CreatePageRoleInvitationRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryParseAssignableRole(request.Role, out var requestedRole))
        {
            throw new BusinessException(ErrorCode.INVALID_PAGE_ROLE);
        }

        var actorRole = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        if (!CanManageRole(actorRole, requestedRole))
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        var activePage = await pagesRepository.ActivePageExistsAsync(pageId, cancellationToken);
        if (!activePage)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        if (!await pagesRepository.UserExistsAsync(request.UserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PAGE_INVITEE_NOT_FOUND);
        }

        if (await pagePostAccessService.IsMemberAsync(pageId, request.UserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALREADY_PAGE_MEMBER);
        }

        if (await pagesRepository.HasPendingInvitationAsync(pageId, request.UserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PAGE_INVITATION_PENDING);
        }

        var now = DateTimeOffset.UtcNow;
        var invitation = new PageRoleInvitation(Guid.NewGuid(), pageId, actorUserId, request.UserId, requestedRole, now);
        pagesRepository.AddPageRoleInvitation(invitation);
        var notification = await notificationService.QueueAsync(request.UserId, actorUserId, NotificationType.PAGE_ROLE_INVITE,
            NotificationEntityType.PAGE_ROLE_INVITATION, invitation.Id, cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        return PagesMapper.ToInvitationResponse(invitation);
    }

    public async Task<PageCursorPageResponse<PageRoleInvitationResponse>> GetMyInvitationsAsync(Guid actorUserId,
        string? cursor, int limit, CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit);
        var (createdAtUtc, id) = DecodeTimelineCursor(cursor);

        var query = pagesRepository.QueryReceivedInvitations(actorUserId);
        if (createdAtUtc is not null)
        {
            query = query.Where(invitation => invitation.CreatedAtUtc < createdAtUtc ||
                invitation.CreatedAtUtc == createdAtUtc && invitation.Id.CompareTo(id!.Value) < 0);
        }

        var invitations = await query.OrderByDescending(invitation => invitation.CreatedAtUtc).ThenByDescending(invitation => invitation.Id)
            .Take(limit + 1).ToListAsync(cancellationToken);
        var items = invitations.Take(limit).Select(PagesMapper.ToInvitationResponse).ToList();
        var next = invitations.Count > limit ? EncodeTimelineCursor(items[^1].CreatedAtUtc, items[^1].Id) : null;
        return new PageCursorPageResponse<PageRoleInvitationResponse>(items, next);
    }

    public async Task<PageRoleInvitationResponse> AcceptInvitationAsync(Guid actorUserId, Guid invitationId,
        CancellationToken cancellationToken = default) =>
        await RespondInvitationAsync(actorUserId, invitationId, true, cancellationToken);

    public async Task<PageRoleInvitationResponse> DeclineInvitationAsync(Guid actorUserId, Guid invitationId,
        CancellationToken cancellationToken = default) =>
        await RespondInvitationAsync(actorUserId, invitationId, false, cancellationToken);

    public async Task<PageMemberResponse> ChangeMemberRoleAsync(Guid actorUserId, Guid pageId, Guid userId,
        ChangePageMemberRoleRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryParseAssignableRole(request.Role, out var requestedRole))
        {
            throw new BusinessException(ErrorCode.INVALID_PAGE_ROLE);
        }

        var actorRole = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        if (!CanManageRole(actorRole, requestedRole))
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        var member = await pagesRepository.FindMemberForUpdateAsync(pageId, userId, cancellationToken);
        if (member is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        if (member.Role == PageRole.OWNER || actorRole == PageRole.ADMIN && member.Role == PageRole.ADMIN)
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        member.ChangeRole(requestedRole, DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        var displayName = await pagesRepository.QueryProfile(userId)
            .Select(profile => profile.DisplayName)
            .SingleAsync(cancellationToken);
        return PagesMapper.ToMemberResponse(member, string.Empty, displayName);
    }

    public async Task RemoveMemberAsync(Guid actorUserId, Guid pageId, Guid userId,
        CancellationToken cancellationToken = default)
    {
        var actorRole = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        var member = await pagesRepository.FindMemberForUpdateAsync(pageId, userId, cancellationToken);
        if (member is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        if (member.Role == PageRole.OWNER || !CanRemoveMember(actorRole, member.Role))
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        pagesRepository.RemovePageMember(member);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task TransferOwnershipAsync(Guid actorUserId, Guid pageId,
        TransferPageOwnershipRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await pagesRepository.FindMemberForUpdateAsync(pageId, actorUserId, cancellationToken);
        if (actor?.Role != PageRole.OWNER)
        {
            throw new BusinessException(ErrorCode.PAGE_FORBIDDEN);
        }

        var target = await pagesRepository.FindMemberForUpdateAsync(pageId, request.UserId, cancellationToken);
        if (target is null)
        {
            throw new BusinessException(ErrorCode.NEW_PAGE_OWNER_MUST_BE_MEMBER);
        }

        if (target.UserId == actorUserId)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        actor.ChangeRole(PageRole.ADMIN, now);
        target.ChangeRole(PageRole.OWNER, now);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<PageRoleInvitationResponse> RespondInvitationAsync(Guid actorUserId, Guid invitationId,
        bool accept, CancellationToken cancellationToken)
    {
        var invitation = await pagesRepository.FindInvitationForUpdateAsync(invitationId, actorUserId, cancellationToken);
        if (invitation is null)
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        if (!await pagesRepository.ActivePageExistsAsync(invitation.PageId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
        }

        try
        {
            var now = DateTimeOffset.UtcNow;
            if (accept)
            {
                if (await pagePostAccessService.IsMemberAsync(invitation.PageId, actorUserId, cancellationToken))
                {
                    throw new BusinessException(ErrorCode.ALREADY_PAGE_MEMBER);
                }

                pagesRepository.AddPageMember(new PageMember(invitation.PageId, actorUserId, invitation.Role, now));
                invitation.Accept(now);
            }
            else
            {
                invitation.Decline(now);
            }

            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            return PagesMapper.ToInvitationResponse(invitation);
        }
        catch (DbUpdateException)
        {
            throw new BusinessException(ErrorCode.ALREADY_PAGE_MEMBER);
        }
    }

    private static bool TryParseAssignableRole(string role, out PageRole parsed) =>
        Enum.TryParse(role, true, out parsed) && Enum.IsDefined(parsed) && parsed != PageRole.OWNER;

    private static bool CanManageRole(PageRole? actorRole, PageRole requestedRole) =>
        actorRole == PageRole.OWNER || actorRole == PageRole.ADMIN && requestedRole is PageRole.EDITOR or PageRole.MODERATOR;

    private static bool CanRemoveMember(PageRole? actorRole, PageRole targetRole) =>
        actorRole == PageRole.OWNER && targetRole != PageRole.OWNER ||
        actorRole == PageRole.ADMIN && targetRole is PageRole.EDITOR or PageRole.MODERATOR;
}
