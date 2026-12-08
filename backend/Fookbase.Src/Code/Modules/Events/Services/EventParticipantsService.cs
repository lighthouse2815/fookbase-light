using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.DTOs.Requests;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Events.Mappers;
using Fookbase.Api.Modules.Events.Repositories;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Events.Services;

public sealed class EventParticipantsService(
    EventsService eventsService,
    EventParticipantsRepository eventParticipantsRepository,
    UserProfileRepository userProfileRepository,
    EventAccessService eventAccessService)
{
    public async Task<EventResponse> RsvpAsync(
        Guid actorUserId,
        Guid eventId,
        SetEventRsvpRequest request,
        CancellationToken cancellationToken = default)
    {
        var participantStatus = Enum.Parse<EventParticipantStatus>(
            request.Status,
            true);

        var eventEntity = await eventsService.GetRequiredEventAsync(
            eventId,
            cancellationToken,
            requirePublished: true);

        await eventAccessService.EnsureCanViewAsync(
            eventEntity,
            actorUserId,
            cancellationToken);

        var existingEventParticipant = await eventParticipantsRepository.FindAsync(
            participantRecord => participantRecord.EventId == eventId && participantRecord.UserId == actorUserId,
            includeDetails: false,
            cancellationToken: cancellationToken);

        if (existingEventParticipant is null)
            await eventParticipantsRepository.InsertAsync(
                new EventParticipant(
                    eventId,
                    actorUserId,
                    participantStatus,
                    DateTimeOffset.UtcNow),
                autoSave: true,
                cancellationToken: cancellationToken);
        else
        {
            existingEventParticipant.SetStatus(
                participantStatus,
                DateTimeOffset.UtcNow);

            await eventParticipantsRepository.UpdateAsync(
                existingEventParticipant,
                autoSave: true,
                cancellationToken: cancellationToken);
        }

        return await eventsService.LoadResponseAsync(
            eventEntity,
            actorUserId,
            cancellationToken);
    }

    public async Task RemoveRsvpAsync(
        Guid actorUserId,
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        var eventEntity = await eventsService.GetRequiredEventAsync(
            eventId,
            cancellationToken,
            requirePublished: true);

        await eventAccessService.EnsureCanViewAsync(
            eventEntity,
            actorUserId,
            cancellationToken);

        var eventParticipant = await eventParticipantsRepository.FindAsync(
            participantRecord => participantRecord.EventId == eventId && participantRecord.UserId == actorUserId,
            includeDetails: false,
            cancellationToken: cancellationToken)
            ?? throw new BusinessException(ErrorCode.EVENT_PARTICIPANT_NOT_FOUND);

        await eventParticipantsRepository.DeleteAsync(
            eventParticipant,
            autoSave: true,
            cancellationToken: cancellationToken);
    }

    public async Task<EventPageResponse<EventParticipantResponse>> ParticipantsAsync(
        Guid actorUserId,
        Guid eventId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var eventEntity = await eventsService.GetRequiredEventAsync(
            eventId,
            cancellationToken);

        await eventAccessService.EnsureCanViewAsync(
            eventEntity,
            actorUserId,
            cancellationToken);

        var participantPage = await eventParticipantsRepository.LoadParticipantsAsync(
            actorUserId,
            eventId,
            offset,
            limit,
            cancellationToken);

        var participantIdentities = await userProfileRepository.LoadAuthorIdentitiesAsync(
            participantPage.Items.Select(participantRow => participantRow.Participant.UserId),
            cancellationToken);

        var participantResponses = participantPage.Items
            .Select(participantRow => EventParticipantMapper.ToParticipantResponse(
                participantRow.Participant,
                participantRow.DisplayName,
                participantIdentities.GetValueOrDefault(participantRow.Participant.UserId)?.AvatarUrl
                    ?? ProfileImageUrls.DefaultAvatar()))
            .ToList();

        return new EventPageResponse<EventParticipantResponse>(
            participantResponses,
            offset,
            limit,
            participantPage.Total);
    }
}
