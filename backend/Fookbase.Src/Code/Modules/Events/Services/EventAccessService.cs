using Fookbase.Api.Modules.Events.Repositories;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Events.Services;

public sealed class EventAccessService(
    EventsRepository eventsRepository,
    EventParticipantsRepository eventParticipantsRepository,
    EventInvitationsRepository eventInvitationsRepository,
    UserBlockService userBlockService)
{
    public Task<bool> CanManageHostAsync(
        Event eventEntity,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (eventEntity.DeletedAtUtc is not null) return Task.FromResult(false);

        return eventEntity.HostType switch
        {
            EventHostType.USER => Task.FromResult(eventEntity.HostId == userId),
            EventHostType.GROUP => eventsRepository.CanManageGroupEventAsync(
                eventEntity.HostId,
                userId,
                cancellationToken),
            EventHostType.PAGE => eventsRepository.CanManagePageEventAsync(
                eventEntity.HostId,
                userId,
                cancellationToken),
            _ => Task.FromResult(false)
        };
    }

    public async Task EnsureCanManageHostAsync(
        Event eventEntity,
        Guid userId,
        CancellationToken cancellationToken = default,
        bool requirePublished = false)
    {
        if ((requirePublished && eventEntity.Status != EventStatus.PUBLISHED) ||
            !await CanManageHostAsync(eventEntity, userId, cancellationToken))
            throw new BusinessException(ErrorCode.EVENT_FORBIDDEN);
    }

    public async Task EnsureCanViewAsync(
        Event eventEntity,
        Guid? userId,
        CancellationToken cancellationToken = default)
    {
        if (userId is null) throw new BusinessException(ErrorCode.EVENT_NOT_FOUND);

        if (await CanManageHostAsync(
            eventEntity,
            userId.Value,
            cancellationToken)) return;

        if (eventEntity.Status == EventStatus.CANCELLED)
        {
            var canViewHost = eventEntity.HostType switch
            {
                EventHostType.USER => !await userBlockService.IsBlockedAsync(
                    userId.Value,
                    eventEntity.HostId,
                    cancellationToken),
                EventHostType.GROUP => await eventsRepository.CanViewGroupHostAsync(
                    eventEntity,
                    userId.Value,
                    cancellationToken),
                EventHostType.PAGE => await eventsRepository.CanViewPageHostAsync(
                    eventEntity,
                    userId.Value,
                    cancellationToken),
                _ => true
            };
            if (!canViewHost) throw new BusinessException(ErrorCode.EVENT_NOT_FOUND);
        }
        else
        {
            if (eventEntity.Status != EventStatus.PUBLISHED)
                throw new BusinessException(ErrorCode.EVENT_NOT_FOUND);

            if (eventEntity.Privacy == EventPrivacy.PUBLIC)
            {
                if (RequiresHostBlockCheck(eventEntity) && await userBlockService.IsBlockedAsync(
                    userId.Value,
                    eventEntity.HostId,
                    cancellationToken))
                    throw new BusinessException(ErrorCode.EVENT_NOT_FOUND);
                return;
            }
        }

        if (!await eventParticipantsRepository.AnyAsync(
            participantRecord =>
                participantRecord.EventId == eventEntity.Id &&
                participantRecord.UserId == userId.Value,
                cancellationToken) &&
            !await eventInvitationsRepository.AnyAsync(
                invitationRecord =>
                    invitationRecord.EventId == eventEntity.Id &&
                    invitationRecord.InviteeUserId == userId.Value &&
                    invitationRecord.Status == EventInvitationStatus.PENDING,
                    cancellationToken))
            throw new BusinessException(ErrorCode.EVENT_NOT_FOUND);
    }

    public async Task<bool> CanPostAsync(
        Event eventEntity,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (eventEntity.DeletedAtUtc is not null || eventEntity.Status != EventStatus.PUBLISHED)
            return false;

        if (await CanManageHostAsync(eventEntity, userId, cancellationToken)) return true;

        // Participants already satisfy the visibility requirement for private published events.
        var isParticipant = await eventParticipantsRepository.AnyAsync(
            participantRecord => participantRecord.EventId == eventEntity.Id && participantRecord.UserId == userId,
            cancellationToken);
        var isHostBlocked = isParticipant && RequiresHostBlockCheck(eventEntity) &&
            await userBlockService.IsBlockedAsync(userId, eventEntity.HostId, cancellationToken);
        return CanPost(eventEntity, false, isParticipant, isHostBlocked);
    }

    internal static bool CanPost(Event eventEntity, bool canManage, bool isParticipant, bool isHostBlocked) =>
        eventEntity.DeletedAtUtc is null && eventEntity.Status == EventStatus.PUBLISHED &&
        (canManage || isParticipant && (!RequiresHostBlockCheck(eventEntity) || !isHostBlocked));

    public async Task EnsureCanPostAsync(
        Event eventEntity,
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        if (!await CanPostAsync(eventEntity, userId, cancellationToken))
            throw new BusinessException(ErrorCode.EVENT_FORBIDDEN);
    }

    private static bool RequiresHostBlockCheck(Event eventEntity) =>
        eventEntity.Privacy == EventPrivacy.PUBLIC && eventEntity.HostType == EventHostType.USER;

    public IQueryable<Post> ApplyDirectAccess(
        IQueryable<Post> posts,
        PostViewerContext? postViewerContext)
    {
        var activeEventPosts = posts.Where(postRecord => postRecord.DeletedAtUtc == null && postRecord.ContainerType == PostContainerType.EVENT);
        if (postViewerContext is null) return activeEventPosts.Where(_ => false);

        return eventsRepository.ApplyPublishedEventAccess(
            activeEventPosts,
            postViewerContext.UserId);
    }
}
