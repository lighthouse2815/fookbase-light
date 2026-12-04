using Fookbase.Api.Modules.Events.Common;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Events.Mappers;
using Fookbase.Api.Modules.Events.Repositories;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Events.Common.EventErrors;

namespace Fookbase.Api.Modules.Events.Services;

public sealed class EventAttendanceService(
    EventsRepository repository,
    UserProfileRepository userProfiles,
    FookbaseUnitOfWork unitOfWork,
    EventAccessService access,
    EventResponseLoader eventResponses,
    NotificationService notifications,
    TimeProvider time)
{
    public async Task<ApplicationResult<EventResponse>> RsvpAsync(Guid actor, Guid id, string status, CancellationToken ct = default)
    {
        var parsed = Enum.Parse<EventParticipantStatus>(status, true);
        var item = await repository.QueryEvents().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null || item.Status != EventStatus.PUBLISHED || !await access.CanViewAsync(item, actor, ct))
            return NotFound<EventResponse>();
        var existing = await repository.FindRsvpForUpdateAsync(id, actor, ct);
        if (existing is null)
            repository.AddEventParticipant(new EventParticipant(
                id,
                actor,
                parsed,
                time.GetUtcNow()));
        else
            existing.SetStatus(parsed, time.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        return ApplicationResult<EventResponse>.Success(await eventResponses.LoadAsync(item, actor, ct));
    }

    public async Task<ApplicationResult> RemoveRsvpAsync(Guid actor, Guid id, CancellationToken ct = default)
    {
        var item = await repository.QueryEvents().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null || item.Status != EventStatus.PUBLISHED || !await access.CanViewAsync(item, actor, ct))
            return NotFound();
        var row = await repository.FindRsvpForUpdateAsync(id, actor, ct);
        if (row is not null)
        {
            repository.RemoveEventParticipant(row);
            await unitOfWork.SaveChangesAsync(ct);
        }
        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult<EventInvitationResponse>> InviteAsync(Guid actor, Guid id, Guid invitee, CancellationToken ct = default)
    {
        var item = await repository.QueryEvents().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null)
            return NotFound<EventInvitationResponse>();
        if (item.Status != EventStatus.PUBLISHED || !await access.CanManageAsync(item, actor, ct))
            return Forbidden<EventInvitationResponse>();
        if (actor == invitee)
            return Bad<EventInvitationResponse>("self_invite", "You cannot invite yourself.");
        if (!await repository.ActiveUserExistsAsync(invitee, ct))
            return NotFound<EventInvitationResponse>();
        if (await repository.IsBlockedAsync(actor, invitee, ct))
            return Bad<EventInvitationResponse>("relationship_unavailable", "This invitation is unavailable.", ApplicationErrorType.CONFLICT);
        if (await repository.HasExistingInvitationAsync(id, invitee, ct))
            return Bad<EventInvitationResponse>("event_invitation_pending", "An invitation is already pending.", ApplicationErrorType.CONFLICT);
        var invitation = new EventInvitation(
            Guid.NewGuid(),
            id,
            actor,
            invitee,
            time.GetUtcNow());
        repository.AddEventInvitation(invitation);
        var notification = await notifications.QueueAsync(
            invitee,
            actor,
            NotificationType.EVENT_INVITE,
            NotificationEntityType.EVENT,
            invitation.Id,
            ct);
        await unitOfWork.SaveChangesAsync(ct);
        if (notification is not null)
            await notifications.PublishAsync(notification, ct);
        return ApplicationResult<EventInvitationResponse>.Success(await ToInvitationAsync(invitation, actor, ct));
    }

    public async Task<ApplicationResult<EventInvitationResponse>> RespondInviteAsync(Guid actor, Guid inviteId, bool accept, CancellationToken ct = default)
    {
        var invitation = await repository.FindInvitationForUpdateAsync(inviteId, actor, ct);
        if (invitation is null)
            return NotFound<EventInvitationResponse>();
        var item = await repository.QueryEvents().SingleOrDefaultAsync(x => x.Id == invitation.EventId, ct);
        if (item is null || item.Status != EventStatus.PUBLISHED)
            return NotFound<EventInvitationResponse>();
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        if (accept)
        {
            invitation.Accept(time.GetUtcNow());
            var participant = await repository.FindRsvpForInvitationAsync(item, actor, ct);
            if (participant is null)
                repository.AddEventParticipant(new EventParticipant(
                    item.Id,
                    actor,
                    EventParticipantStatus.GOING,
                    time.GetUtcNow()));
            else
                participant.SetStatus(EventParticipantStatus.GOING, time.GetUtcNow());
        }
        else
            invitation.Decline(time.GetUtcNow());
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return ApplicationResult<EventInvitationResponse>.Success(await ToInvitationAsync(invitation, actor, ct));
    }

    public async Task<ApplicationResult<EventCursorPageResponse<EventInvitationResponse>>> InvitationsAsync(Guid actor, string? cursor, int limit, CancellationToken ct = default)
    {
        var after = EventCursor.DecodeOrNull(cursor);
        var query = repository.QueryReceivedInvitations(actor);
        if (after is not null)
            query = query.Where(x => x.CreatedAtUtc < after.Timestamp || x.CreatedAtUtc == after.Timestamp && x.Id.CompareTo(after.Id) < 0);
        var rows = await query.OrderByDescending(x => x.CreatedAtUtc).ThenByDescending(x => x.Id).Take(limit + 1).ToListAsync(ct);
        var items = new List<EventInvitationResponse>();
        foreach (var row in rows.Take(limit)) items.Add(await ToInvitationAsync(row, actor, ct));
        return ApplicationResult<EventCursorPageResponse<EventInvitationResponse>>.Success(new(
            items,
            rows.Count > limit ? new EventCursor(rows[limit - 1].CreatedAtUtc, rows[limit - 1].Id).Encode() : null));
    }

    public async Task<ApplicationResult<EventCursorPageResponse<EventParticipantResponse>>> ParticipantsAsync(Guid actor, Guid id, string? cursor, int limit, CancellationToken ct = default)
    {
        var item = await repository.QueryEvents().SingleOrDefaultAsync(x => x.Id == id, ct);
        if (item is null || !await access.CanViewAsync(item, actor, ct))
            return NotFound<EventCursorPageResponse<EventParticipantResponse>>();
        var after = EventCursor.DecodeOrNull(cursor);
        var rows = await repository.LoadParticipantsAsync(actor, id, after, limit, ct);
        var page = rows.Take(limit).ToList();
        var profiles = await userProfiles.LoadAuthorIdentitiesAsync(page.Select(row => row.Participant.UserId), ct);
        var items = page.Select(x => EventsMapper.ToParticipantResponse(
            x.Participant,
            string.Empty,
            x.DisplayName,
            profiles.GetValueOrDefault(x.Participant.UserId)?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar())).ToList();
        return ApplicationResult<EventCursorPageResponse<EventParticipantResponse>>.Success(new(
            items,
            rows.Count > limit ? new EventCursor(rows[limit - 1].Participant.RespondedAtUtc, rows[limit - 1].Participant.UserId).Encode() : null));
    }

    private async Task<EventInvitationResponse> ToInvitationAsync(EventInvitation invitation, Guid viewer, CancellationToken ct)
    {
        var item = await repository.QueryEvents().SingleOrDefaultAsync(x => x.Id == invitation.EventId, ct);
        return EventsMapper.ToInvitationResponse(invitation, item is null ? null : await eventResponses.LoadAsync(item, viewer, ct));
    }
}
