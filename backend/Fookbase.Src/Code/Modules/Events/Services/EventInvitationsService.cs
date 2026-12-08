using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.DTOs.Requests;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Events.Mappers;
using Fookbase.Api.Modules.Events.Repositories;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Events.Services;

public sealed class EventInvitationsService(
    EventsService eventsService,
    EventsRepository eventsRepository,
    EventInvitationsRepository eventInvitationsRepository,
    EventParticipantsRepository eventParticipantsRepository,
    UserManager<User> userManager,
    UserBlockService userBlockService,
    UserProfileRepository userProfileRepository,
    EventAccessService eventAccessService,
    NotificationService notificationService)
{
    public async Task<EventInvitationResponse> InviteAsync(
        Guid actorUserId,
        Guid eventId,
        CreateEventInvitationRequest request,
        CancellationToken cancellationToken = default)
    {
        var inviteeUserId = request.UserId;
        var eventEntity = await eventsService.GetRequiredEventAsync(eventId, cancellationToken);

        await eventAccessService.EnsureCanManageHostAsync(
            eventEntity,
            actorUserId,
            cancellationToken,
            requirePublished: true);

        if (actorUserId == inviteeUserId)
            throw new BusinessException(ErrorCode.SELF_EVENT_INVITATION_NOT_ALLOWED);

        if (!await userManager.Users.AnyAsync(
            userRecord => userRecord.Id == inviteeUserId,
            cancellationToken))
            throw new BusinessException(ErrorCode.USER_NOT_FOUND);

        await userBlockService.EnsureNotBlockedAsync(
            actorUserId,
            inviteeUserId,
            cancellationToken);

        if (await eventInvitationsRepository.AnyAsync(invitationRecord =>
            invitationRecord.EventId == eventId &&
            invitationRecord.InviteeUserId == inviteeUserId &&
            invitationRecord.Status == EventInvitationStatus.PENDING,
            cancellationToken))
            throw new BusinessException(ErrorCode.EVENT_INVITATION_PENDING);

        var eventInvitation = new EventInvitation(
            Guid.NewGuid(),
            eventId,
            actorUserId,
            inviteeUserId,
            DateTimeOffset.UtcNow);

        await eventInvitationsRepository.InsertAsync(
            eventInvitation,
            cancellationToken: cancellationToken);

        await notificationService.SaveAndSendAsync(
            inviteeUserId,
            actorUserId,
            NotificationType.EVENT_INVITE,
            NotificationEntityType.EVENT,
            eventInvitation.Id,
            cancellationToken);

        return EventInvitationMapper.ToInvitationResponse(eventInvitation);
    }

    public async Task<EventInvitationResponse> RespondInviteAsync(
        Guid actorUserId,
        Guid invitationId,
        bool acceptInvitation,
        CancellationToken cancellationToken = default)
    {
        var eventInvitation = await eventInvitationsRepository.FindAsync(
            invitationRecord => invitationRecord.Id == invitationId && invitationRecord.InviteeUserId == actorUserId,
            includeDetails: false,
            cancellationToken: cancellationToken)
        ?? throw new BusinessException(ErrorCode.EVENT_NOT_FOUND);

        var eventEntity = await eventsService.GetRequiredEventAsync(
            eventInvitation.EventId,
            cancellationToken,
            requirePublished: true);

        if (acceptInvitation)
        {
            eventInvitation.Accept(DateTimeOffset.UtcNow);

            var eventParticipant = await eventParticipantsRepository.FindAsync(
                participantRecord => participantRecord.EventId == eventEntity.Id && participantRecord.UserId == actorUserId,
                includeDetails: false,
                cancellationToken: cancellationToken);

            if (eventParticipant is null)
                await eventParticipantsRepository.InsertAsync(
                    new EventParticipant(
                        eventEntity.Id,
                        actorUserId,
                        EventParticipantStatus.GOING,
                        DateTimeOffset.UtcNow),
                    cancellationToken: cancellationToken);
            else
                eventParticipant.SetStatus(
                    EventParticipantStatus.GOING,
                    DateTimeOffset.UtcNow);
        }
        else
            eventInvitation.Decline(DateTimeOffset.UtcNow);

        await eventInvitationsRepository.UpdateAsync(
            eventInvitation,
            autoSave: true,
            cancellationToken: cancellationToken);

        return EventInvitationMapper.ToInvitationResponse(eventInvitation);
    }

    public async Task<EventPageResponse<EventInvitationResponse>> GetInvitationsAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var invitationPage = await eventInvitationsRepository.LoadReceivedPageAsync(
            actorUserId,
            offset,
            limit,
            cancellationToken);

        var summariesByEventId = await eventsRepository.LoadInvitationSummariesAsync(
            invitationPage.Items.Select(eventInvitation => eventInvitation.EventId).Distinct().ToArray(),
            cancellationToken);

        var invitersById = await userProfileRepository.LoadAuthorIdentitiesAsync(
            invitationPage.Items.Select(eventInvitation => eventInvitation.InviterUserId),
            cancellationToken,
            viewerUserId: actorUserId);

        var invitationResponses = invitationPage.Items
            .Select(eventInvitation =>
            {
                var inviter = invitersById.GetValueOrDefault(eventInvitation.InviterUserId);

                return EventInvitationMapper.ToInvitationResponse(
                    eventInvitation,
                    summariesByEventId.GetValueOrDefault(eventInvitation.EventId),
                    inviter?.DisplayName,
                    inviter?.AvatarUrl);
            })
            .ToList();

        return new EventPageResponse<EventInvitationResponse>(
            invitationResponses,
            offset,
            limit,
            invitationPage.Total);
    }
}
