using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.DTOs.Requests;
using Fookbase.Api.Modules.Pages.DTOs.Responses;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Pages.Mappers;
using Fookbase.Api.Modules.Pages.Repositories;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Pages.Common.PageErrors;
using static Fookbase.Api.Modules.Pages.Common.PagePagination;

namespace Fookbase.Api.Modules.Pages.Services;

public sealed class PageMembershipService(
    PagesRepository repository,
    FookbaseUnitOfWork unitOfWork,
    PagePostAccessService pagePostAccessService,
    NotificationService notificationService,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<PageCursorPageResponse<PageMemberResponse>>> GetMembersAsync(Guid actorUserId, Guid pageId,
        string? cursor, int limit, CancellationToken cancellationToken = default)
    {
        if (!TryPagination(limit, out var error) || !TryDecodeTimelineCursor(cursor, out var joinedAtUtc, out var id))
        {
            return ApplicationResult<PageCursorPageResponse<PageMemberResponse>>.Failure(error ?? InvalidCursor());
        }

        if (!await pagePostAccessService.IsMemberAsync(pageId, actorUserId, cancellationToken))
        {
            return Forbidden<PageCursorPageResponse<PageMemberResponse>>();
        }

        var query = repository.QueryPageMembers(pageId);
        if (joinedAtUtc is not null)
        {
            query = query.Where(member => member.JoinedAtUtc < joinedAtUtc ||
                member.JoinedAtUtc == joinedAtUtc && member.UserId.CompareTo(id!.Value) < 0);
        }

        var rows = await (from member in query
                          join profile in repository.QueryUserProfiles() on member.UserId equals profile.UserId
                          orderby member.JoinedAtUtc descending, member.UserId descending
                          select new PageMemberResponse(
                              member.UserId, PublicProfileHandle.From(profile.User.UserName), profile.DisplayName,
                              PagesMapper.RoleName(member.Role), member.JoinedAtUtc))
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var items = rows.Take(limit).ToList();
        var next = rows.Count > limit ? EncodeTimelineCursor(items[^1].JoinedAtUtc, items[^1].UserId) : null;
        return ApplicationResult<PageCursorPageResponse<PageMemberResponse>>.Success(new(items, next));
    }

    public async Task<ApplicationResult<PageRoleInvitationResponse>> InviteAsync(Guid actorUserId, Guid pageId,
        CreatePageRoleInvitationRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryParseAssignableRole(request.Role, out var requestedRole))
        {
            return Validation<PageRoleInvitationResponse>("invalid_page_role", "Role must be admin, editor, or moderator.");
        }

        var actorRole = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        if (!CanManageRole(actorRole, requestedRole))
        {
            return Forbidden<PageRoleInvitationResponse>();
        }

        var activePage = await repository.ActivePageExistsAsync(pageId, cancellationToken);
        if (!activePage)
        {
            return NotFound<PageRoleInvitationResponse>();
        }

        if (!await repository.UserExistsAsync(request.UserId, cancellationToken))
        {
            return Validation<PageRoleInvitationResponse>("invitee_not_found", "The invited user was not found.");
        }

        if (await pagePostAccessService.IsMemberAsync(pageId, request.UserId, cancellationToken))
        {
            return Conflict<PageRoleInvitationResponse>("already_page_member", "This user already manages the Page.");
        }

        if (await repository.HasPendingInvitationAsync(pageId, request.UserId, cancellationToken))
        {
            return Conflict<PageRoleInvitationResponse>("page_invitation_pending", "A Page role invitation is already pending for this user.");
        }

        var now = timeProvider.GetUtcNow();
        var invitation = new PageRoleInvitation(Guid.NewGuid(), pageId, actorUserId, request.UserId, requestedRole, now);
        repository.AddPageRoleInvitation(invitation);
        var notification = await notificationService.QueueAsync(request.UserId, actorUserId, NotificationType.PAGE_ROLE_INVITE,
            NotificationEntityType.PAGE_ROLE_INVITATION, invitation.Id, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        return ApplicationResult<PageRoleInvitationResponse>.Success(PagesMapper.ToInvitationResponse(invitation));
    }

    public async Task<ApplicationResult<PageCursorPageResponse<PageRoleInvitationResponse>>> GetMyInvitationsAsync(Guid actorUserId,
        string? cursor, int limit, CancellationToken cancellationToken = default)
    {
        if (!TryPagination(limit, out var error) || !TryDecodeTimelineCursor(cursor, out var createdAtUtc, out var id))
        {
            return ApplicationResult<PageCursorPageResponse<PageRoleInvitationResponse>>.Failure(error ?? InvalidCursor());
        }

        var query = repository.QueryReceivedInvitations(actorUserId);
        if (createdAtUtc is not null)
        {
            query = query.Where(invitation => invitation.CreatedAtUtc < createdAtUtc ||
                invitation.CreatedAtUtc == createdAtUtc && invitation.Id.CompareTo(id!.Value) < 0);
        }

        var invitations = await query.OrderByDescending(invitation => invitation.CreatedAtUtc).ThenByDescending(invitation => invitation.Id)
            .Take(limit + 1).ToListAsync(cancellationToken);
        var items = invitations.Take(limit).Select(PagesMapper.ToInvitationResponse).ToList();
        var next = invitations.Count > limit ? EncodeTimelineCursor(items[^1].CreatedAtUtc, items[^1].Id) : null;
        return ApplicationResult<PageCursorPageResponse<PageRoleInvitationResponse>>.Success(new(items, next));
    }

    public async Task<ApplicationResult<PageRoleInvitationResponse>> AcceptInvitationAsync(Guid actorUserId, Guid invitationId,
        CancellationToken cancellationToken = default) =>
        await RespondInvitationAsync(actorUserId, invitationId, true, cancellationToken);

    public async Task<ApplicationResult<PageRoleInvitationResponse>> DeclineInvitationAsync(Guid actorUserId, Guid invitationId,
        CancellationToken cancellationToken = default) =>
        await RespondInvitationAsync(actorUserId, invitationId, false, cancellationToken);

    public async Task<ApplicationResult<PageMemberResponse>> ChangeMemberRoleAsync(Guid actorUserId, Guid pageId, Guid userId,
        ChangePageMemberRoleRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryParseAssignableRole(request.Role, out var requestedRole))
        {
            return Validation<PageMemberResponse>("invalid_page_role", "Role must be admin, editor, or moderator.");
        }

        var actorRole = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        if (!CanManageRole(actorRole, requestedRole))
        {
            return Forbidden<PageMemberResponse>();
        }

        var member = await repository.FindMemberForUpdateAsync(pageId, userId, cancellationToken);
        if (member is null)
        {
            return NotFound<PageMemberResponse>();
        }

        if (member.Role == PageRole.OWNER || actorRole == PageRole.ADMIN && member.Role == PageRole.ADMIN)
        {
            return Forbidden<PageMemberResponse>();
        }

        member.ChangeRole(requestedRole, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var profile = await repository.QueryProfile(userId)
            .Select(profile => new { Username = profile.User.UserName, profile.DisplayName })
            .SingleAsync(cancellationToken);
        return ApplicationResult<PageMemberResponse>.Success(PagesMapper.ToMemberResponse(member, PublicProfileHandle.From(profile.Username), profile.DisplayName));
    }

    public async Task<ApplicationResult> RemoveMemberAsync(Guid actorUserId, Guid pageId, Guid userId,
        CancellationToken cancellationToken = default)
    {
        var actorRole = await pagePostAccessService.GetRoleAsync(pageId, actorUserId, cancellationToken);
        var member = await repository.FindMemberForUpdateAsync(pageId, userId, cancellationToken);
        if (member is null)
        {
            return NotFound();
        }

        if (member.Role == PageRole.OWNER || !CanRemoveMember(actorRole, member.Role))
        {
            return Forbidden();
        }

        repository.RemovePageMember(member);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult> TransferOwnershipAsync(Guid actorUserId, Guid pageId,
        TransferPageOwnershipRequest request, CancellationToken cancellationToken = default)
    {
        var actor = await repository.FindMemberForUpdateAsync(pageId, actorUserId, cancellationToken);
        if (actor?.Role != PageRole.OWNER)
        {
            return Forbidden();
        }

        var target = await repository.FindMemberForUpdateAsync(pageId, request.UserId, cancellationToken);
        if (target is null)
        {
            return Validation("new_owner_must_be_member", "The new owner must already manage this Page.");
        }

        if (target.UserId == actorUserId)
        {
            return ApplicationResult.Success();
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            actor.ChangeRole(PageRole.ADMIN, now);
            target.ChangeRole(PageRole.OWNER, now);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ApplicationResult.Success();
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task<ApplicationResult<PageRoleInvitationResponse>> RespondInvitationAsync(Guid actorUserId, Guid invitationId,
        bool accept, CancellationToken cancellationToken)
    {
        var invitation = await repository.FindInvitationForUpdateAsync(invitationId, actorUserId, cancellationToken);
        if (invitation is null)
        {
            return NotFound<PageRoleInvitationResponse>();
        }

        if (!await repository.ActivePageExistsAsync(invitation.PageId, cancellationToken))
        {
            return NotFound<PageRoleInvitationResponse>();
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var now = timeProvider.GetUtcNow();
            if (accept)
            {
                if (await pagePostAccessService.IsMemberAsync(invitation.PageId, actorUserId, cancellationToken))
                {
                    return Conflict<PageRoleInvitationResponse>("already_page_member", "You already manage this Page.");
                }

                repository.AddPageMember(new PageMember(invitation.PageId, actorUserId, invitation.Role, now));
                invitation.Accept(now);
            }
            else
            {
                invitation.Decline(now);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return ApplicationResult<PageRoleInvitationResponse>.Success(PagesMapper.ToInvitationResponse(invitation));
        }
        catch (DbUpdateException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            return Conflict<PageRoleInvitationResponse>("already_page_member", "You already manage this Page.");
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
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
