using Fookbase.Api.Modules.Events.Repositories;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Events.DTOs.Requests;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Events.Mappers;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Events.Services;

public sealed class EventsService(
    EventsRepository eventsRepository,
    EventParticipantsRepository eventParticipantsRepository,
    MediaService mediaService,
    EventAccessService eventAccessService,
    UserProfileRepository userProfileRepository,
    NotificationService notificationService)
{
    internal async Task<Event> GetRequiredEventAsync(
        Guid eventId,
        CancellationToken cancellationToken,
        bool requirePublished = false)
    {
        var eventEntity = await eventsRepository.FindActiveEventAsync(eventId, cancellationToken);

        if (eventEntity is null || (requirePublished && eventEntity.Status != EventStatus.PUBLISHED))
            throw new BusinessException(ErrorCode.EVENT_NOT_FOUND);

        return eventEntity;
    }

    public async Task<EventResponse> CreateAsync(
        Guid actorUserId,
        CreateEventRequest createEventRequest,
        CancellationToken cancellationToken = default)
    {
        var eventStatus = createEventRequest.Status ?? EventStatus.PUBLISHED;

        var hostId = createEventRequest.HostType == EventHostType.USER
        ? actorUserId : createEventRequest.HostId!.Value;

        var eventEntity = new Event(
            Guid.NewGuid(),
            createEventRequest.Name,
            createEventRequest.Description,
            createEventRequest.HostType!.Value,
            hostId,
            actorUserId,
            createEventRequest.Privacy!.Value,
            createEventRequest.LocationType!.Value,
            createEventRequest.LocationName,
            createEventRequest.Address,
            createEventRequest.OnlineUrl,
            createEventRequest.StartsAtUtc,
            createEventRequest.EndsAtUtc,
            eventStatus,
            DateTimeOffset.UtcNow);

        await eventAccessService.EnsureCanManageHostAsync(
            eventEntity,
            actorUserId,
            cancellationToken);

        if (createEventRequest.CoverMediaId is not null)
            await mediaService.ValidateEventCoverImageAsync(
                actorUserId,
                createEventRequest.CoverMediaId.Value,
                cancellationToken);

        eventEntity.SetCover(
            createEventRequest.CoverMediaId,
            DateTimeOffset.UtcNow);

        await eventsRepository.InsertAsync(
            eventEntity,
            autoSave: true,
            cancellationToken: cancellationToken);

        return await LoadResponseAsync(
            eventEntity,
            actorUserId,
            cancellationToken);
    }

    public async Task<EventResponse> GetAsync(
        Guid eventId,
        Guid? viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var eventEntity = await GetRequiredEventAsync(
            eventId,
            cancellationToken);

        await eventAccessService.EnsureCanViewAsync(
            eventEntity,
            viewerUserId,
            cancellationToken);

        return await LoadResponseAsync(
            eventEntity,
            viewerUserId,
            cancellationToken);
    }

    public async Task<EventResponse> UpdateAsync(
        Guid actorUserId,
        Guid eventId,
        UpdateEventRequest updateEventRequest,
        CancellationToken cancellationToken = default)
    {
        var eventEntity = await GetRequiredEventAsync(
            eventId,
            cancellationToken);

        await eventAccessService.EnsureCanManageHostAsync(
            eventEntity,
            actorUserId,
            cancellationToken);

        var coverMediaId = updateEventRequest.RemoveCover
        ? null : updateEventRequest.CoverMediaId ?? eventEntity.CoverMediaId;

        if (updateEventRequest.CoverMediaId is not null)
            await mediaService.ValidateEventCoverImageAsync(
                actorUserId,
                updateEventRequest.CoverMediaId.Value,
                cancellationToken);

        var previousEventDetails = (
            eventEntity.StartsAtUtc,
            eventEntity.EndsAtUtc,
            eventEntity.LocationType,
            eventEntity.LocationName,
            eventEntity.Address,
            eventEntity.OnlineUrl);

        eventEntity.Update(
            updateEventRequest.Name,
            updateEventRequest.Description,
            updateEventRequest.Privacy!.Value,
            updateEventRequest.LocationType!.Value,
            updateEventRequest.LocationName,
            updateEventRequest.Address,
            updateEventRequest.OnlineUrl,
            updateEventRequest.StartsAtUtc,
            updateEventRequest.EndsAtUtc,
            DateTimeOffset.UtcNow);

        var eventDetailsChanged = previousEventDetails != (
            eventEntity.StartsAtUtc,
            eventEntity.EndsAtUtc,
            eventEntity.LocationType,
            eventEntity.LocationName,
            eventEntity.Address,
            eventEntity.OnlineUrl);

        eventEntity.SetCover(
            coverMediaId,
            DateTimeOffset.UtcNow);

        var recipientUserIds = eventDetailsChanged
            ? await eventParticipantsRepository.LoadUserIdsAsync(eventEntity.Id, cancellationToken)
            : [];

        await notificationService.SaveAndSendEventAsync(
            recipientUserIds,
            eventEntity.CreatedByUserId,
            NotificationType.EVENT_UPDATED,
            eventEntity.Id,
            cancellationToken);

        return await LoadResponseAsync(
            eventEntity,
            actorUserId,
            cancellationToken);
    }

    public Task<EventResponse> PublishAsync(
        Guid actorUserId,
        Guid eventId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(
            actorUserId,
            eventId,
            false,
            cancellationToken);

    public Task<EventResponse> CancelAsync(
        Guid actorUserId,
        Guid eventId,
        CancellationToken cancellationToken = default) =>
        TransitionAsync(
            actorUserId,
            eventId,
            true,
            cancellationToken);

    public async Task DeleteAsync(
        Guid actorUserId,
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        var eventEntity = await GetRequiredEventAsync(
            eventId,
            cancellationToken);

        await eventAccessService.EnsureCanManageHostAsync(
            eventEntity,
            actorUserId,
            cancellationToken);

        eventEntity.Delete(DateTimeOffset.UtcNow);

        await eventsRepository.UpdateAsync(
            eventEntity,
            autoSave: true,
            cancellationToken: cancellationToken);
    }

    public async Task<EventPageResponse<EventResponse>> GetMineAsync(
        Guid actorUserId,
        EventListRequest request,
        CancellationToken cancellationToken = default) =>
        await ListAsync(
            await eventsRepository.QueryManagedEventsAsync(actorUserId),
            actorUserId,
            request,
            cancellationToken);

    public async Task<EventPageResponse<EventResponse>> UpcomingAsync(
        Guid actorUserId,
        EventListRequest request,
        CancellationToken cancellationToken = default) =>
        await ListAsync(
            await eventsRepository.QueryUpcomingEventsAsync(
                actorUserId,
                DateTimeOffset.UtcNow),
            actorUserId,
            request,
            cancellationToken);

    public async Task<EventPageResponse<EventResponse>> GetFriendsAndFollowingAsync(
        Guid actorUserId,
        EventListRequest request,
        CancellationToken cancellationToken = default) =>
        await ListAsync(
            await eventsRepository.QueryFriendsAndFollowingEventsAsync(
                actorUserId,
                DateTimeOffset.UtcNow),
            actorUserId,
            request,
            cancellationToken);

    public async Task<EventPageResponse<EventResponse>> GetHistoryAsync(
        Guid actorUserId,
        EventListRequest request,
        CancellationToken cancellationToken = default) =>
        await ListAsync(
            await eventsRepository.QueryHistoryAsync(actorUserId, DateTimeOffset.UtcNow),
            actorUserId,
            request,
            cancellationToken,
            orderByLatestEnd: true);

    public async Task<EventPageResponse<EventResponse>> DiscoverAsync(
        Guid actorUserId,
        string? searchText,
        EventListRequest request,
        CancellationToken cancellationToken = default) =>
        await ListAsync(
            await eventsRepository.QueryDiscoverEventsAsync(searchText, DateTimeOffset.UtcNow),
            actorUserId,
            request,
            cancellationToken);

    internal async Task<EventResponse> LoadResponseAsync(
        Event eventEntity,
        Guid? viewerUserId,
        CancellationToken cancellationToken) =>
        (await LoadResponsesAsync([eventEntity], viewerUserId, cancellationToken))[0];

    private async Task<IReadOnlyList<EventResponse>> LoadResponsesAsync(
        IReadOnlyList<Event> events,
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (events.Count == 0) return [];

        var eventIds = events.Select(eventEntity => eventEntity.Id).Distinct().ToArray();
        var responseData = await eventsRepository.LoadResponseDataAsync(eventIds, viewerUserId, cancellationToken);
        var participantSummaries = await eventParticipantsRepository.LoadSummariesAsync(eventIds, viewerUserId, cancellationToken);
        var userHostIds = events
            .Where(eventEntity => eventEntity.HostType is not (EventHostType.GROUP or EventHostType.PAGE))
            .Select(eventEntity => eventEntity.HostId);
        var hostIdentities = await userProfileRepository.LoadAuthorIdentitiesAsync(userHostIds, cancellationToken);
        var responses = new List<EventResponse>(events.Count);

        foreach (var eventEntity in events)
        {
            var data = responseData[eventEntity.Id];
            var summary = participantSummaries[eventEntity.Id];
            var hostIdentity = hostIdentities.GetValueOrDefault(eventEntity.HostId);
            var host = data.Host ?? EventsMapper.ToHostResponse(
                eventEntity,
                "user",
                hostIdentity?.DisplayName ?? "User",
                avatarUrl: hostIdentity?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar());
            var canPost = viewerUserId is not null && EventAccessService.CanPost(
                eventEntity, data.CanManage, summary.ViewerStatus is not null, data.IsHostBlocked);

            responses.Add(EventsMapper.ToEventResponse(
                eventEntity,
                host,
                data.CoverUrl,
                summary.GoingCount,
                summary.InterestedCount,
                summary.ViewerStatus?.ToString().ToLowerInvariant(),
                summary.ViewerRespondedAtUtc,
                data.CanManage,
                canPost));
        }

        return responses;
    }

    private async Task<EventResponse> TransitionAsync(
        Guid actorUserId,
        Guid eventId,
        bool cancelEvent,
        CancellationToken cancellationToken)
    {
        var eventEntity = await GetRequiredEventAsync(
            eventId,
            cancellationToken);

        await eventAccessService.EnsureCanManageHostAsync(
            eventEntity,
            actorUserId,
            cancellationToken);

        if (cancelEvent)
        {
            eventEntity.Cancel(DateTimeOffset.UtcNow);

            var recipientUserIds = await eventParticipantsRepository.LoadUserIdsAsync(
                eventEntity.Id,
                cancellationToken);

            await notificationService.SaveAndSendEventAsync(
                recipientUserIds,
                eventEntity.CreatedByUserId,
                NotificationType.EVENT_CANCELLED,
                eventEntity.Id,
                cancellationToken);
        }
        else
        {
            eventEntity.Publish(DateTimeOffset.UtcNow);
            await eventsRepository.UpdateAsync(
                eventEntity,
                autoSave: true,
                cancellationToken: cancellationToken);
        }

        return await LoadResponseAsync(
            eventEntity,
            actorUserId,
            cancellationToken);
    }

    private async Task<EventPageResponse<EventResponse>> ListAsync(
        IQueryable<Event> eventsQuery,
        Guid actorUserId,
        EventListRequest request,
        CancellationToken cancellationToken,
        bool orderByLatestEnd = false)
    {
        var page = await eventsRepository.LoadPageAsync(eventsQuery, actorUserId, request, orderByLatestEnd, cancellationToken);

        return new EventPageResponse<EventResponse>(
            await LoadResponsesAsync(page.Items, actorUserId, cancellationToken),
            page.Offset,
            page.Limit,
            page.Total);
    }
}
