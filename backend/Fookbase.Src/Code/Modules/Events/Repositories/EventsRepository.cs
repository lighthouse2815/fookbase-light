using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.DTOs.Requests;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Events.Projections;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Events.Repositories;

public sealed class EventsRepository(
    FookbaseDbContextProvider fookbaseDbContextProvider,
    FriendshipRepository friendshipRepository)
    : EfCoreRepository<FookbaseDbContext, Event>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<Event?> FindActiveEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        FindAsync(
            eventRecord => eventRecord.Id == eventId && eventRecord.DeletedAtUtc == null,
            includeDetails: false,
            cancellationToken: cancellationToken);

    internal async Task<EventPageResponse<Event>> LoadPageAsync(
        IQueryable<Event> eventsQuery,
        Guid actorUserId,
        EventListRequest request,
        bool orderByLatestEnd,
        CancellationToken cancellationToken)
    {
        if (request.StartsFromUtc?.ToUniversalTime() is { } startsFromUtc)
            eventsQuery = eventsQuery.Where(eventRecord => eventRecord.StartsAtUtc >= startsFromUtc);

        if (request.StartsBeforeUtc?.ToUniversalTime() is { } startsBeforeUtc)
            eventsQuery = eventsQuery.Where(eventRecord => eventRecord.StartsAtUtc < startsBeforeUtc);

        if (request.LocationType is { } locationType)
            eventsQuery = eventsQuery.Where(eventRecord => eventRecord.LocationType == locationType);

        if (request.Rsvp is { } rsvp)
            eventsQuery = eventsQuery.Where(eventRecord => eventRecord.Participants.Any(participant =>
                participant.UserId == actorUserId && participant.Status == rsvp));

        var totalCount = await eventsQuery.CountAsync(cancellationToken);
        eventsQuery = eventsQuery.AsNoTracking();
        var orderedEvents = (request.Sort, orderByLatestEnd) switch
        {
            (EventListSort.POPULAR, _) => eventsQuery
                .OrderByDescending(eventRecord => eventRecord.Participants.Count(participant =>
                    participant.Status == EventParticipantStatus.GOING || participant.Status == EventParticipantStatus.INTERESTED))
                .ThenBy(eventRecord => eventRecord.StartsAtUtc),
            (_, true) => eventsQuery.OrderByDescending(eventRecord => eventRecord.EndsAtUtc ?? eventRecord.StartsAtUtc),
            _ => eventsQuery.OrderBy(eventRecord => eventRecord.StartsAtUtc)
        };
        var events = await orderedEvents
            .ThenBy(eventRecord => eventRecord.Id)
            .Skip(request.Offset)
            .Take(request.Limit)
            .ToListAsync(cancellationToken);

        return new EventPageResponse<Event>(events, request.Offset, request.Limit, totalCount);
    }

    internal async Task<Dictionary<Guid, EventInvitationSummary>> LoadInvitationSummariesAsync(
        Guid[] eventIds,
        CancellationToken cancellationToken)
    {
        if (eventIds.Length == 0)
            return [];

        var events = (await GetQueryableAsync()).AsNoTracking()
            .Where(eventRecord => eventIds.Contains(eventRecord.Id) && eventRecord.DeletedAtUtc == null);
        var participantCounts = dbContext.EventParticipants
            .Where(participant => eventIds.Contains(participant.EventId))
            .GroupBy(participant => participant.EventId)
            .Select(participants => new
            {
                EventId = participants.Key,
                GoingCount = (int?)participants.Count(participant => participant.Status == EventParticipantStatus.GOING),
                InterestedCount = (int?)participants.Count(participant => participant.Status == EventParticipantStatus.INTERESTED)
            });

        var readyCoverMedia = MediaRepository.ReadyAssets(dbContext.MediaAssets.AsNoTracking());
        var rows =
            from eventRecord in events
            join counts in participantCounts on eventRecord.Id equals counts.EventId into countsByEvent
            from counts in countsByEvent.DefaultIfEmpty()
            from cover in readyCoverMedia.Where(asset => asset.Id == eventRecord.CoverMediaId).DefaultIfEmpty()
            from groupHost in dbContext.Groups.Where(groupRecord =>
                eventRecord.HostType == EventHostType.GROUP && groupRecord.Id == eventRecord.HostId).DefaultIfEmpty()
            from pageHost in dbContext.Pages.Where(page =>
                eventRecord.HostType == EventHostType.PAGE && page.Id == eventRecord.HostId).DefaultIfEmpty()
            from userHost in dbContext.UserProfiles.Where(profile =>
                eventRecord.HostType != EventHostType.GROUP && eventRecord.HostType != EventHostType.PAGE &&
                profile.UserId == eventRecord.HostId).DefaultIfEmpty()
            select new
            {
                eventRecord.Id,
                eventRecord.Name,
                eventRecord.StartsAtUtc,
                CoverUrl = cover == null ? null : cover.Url,
                eventRecord.Privacy,
                HostName = eventRecord.HostType == EventHostType.GROUP
                    ? groupHost.Name ?? "Group"
                    : eventRecord.HostType == EventHostType.PAGE
                        ? pageHost.Name ?? "Page"
                        : userHost.DisplayName ?? "User",
                GoingCount = counts.GoingCount ?? 0,
                InterestedCount = counts.InterestedCount ?? 0
            };

        return await rows.ToDictionaryAsync(row => row.Id, row => new EventInvitationSummary(
            row.Id,
            row.Name,
            row.StartsAtUtc,
            row.HostName,
            row.CoverUrl,
            row.Privacy.ToString().ToLowerInvariant(),
            row.GoingCount,
            row.InterestedCount), cancellationToken);
    }

    internal Task<bool> CanManageGroupEventAsync(
        Guid groupId,
        Guid userId,
        CancellationToken cancellationToken) =>
        QueryManagedGroupIds(userId).AnyAsync(id => id == groupId, cancellationToken);

    internal Task<bool> CanManagePageEventAsync(
        Guid pageId,
        Guid userId,
        CancellationToken cancellationToken) =>
        QueryManagedPageIds(userId).AnyAsync(id => id == pageId, cancellationToken);

    private IQueryable<Guid> QueryManagedGroupIds(Guid? userId) =>
        dbContext.GroupMembers.AsNoTracking()
            .Where(member => member.UserId == userId &&
                (member.Role == GroupMemberRole.OWNER || member.Role == GroupMemberRole.ADMIN || member.Role == GroupMemberRole.MODERATOR))
            .Select(member => member.GroupId);

    private IQueryable<Guid> QueryManagedPageIds(Guid? userId) =>
        dbContext.PageMembers.AsNoTracking()
            .Where(member => member.UserId == userId &&
                (member.Role == PageRole.OWNER || member.Role == PageRole.ADMIN || member.Role == PageRole.EDITOR))
            .Select(member => member.PageId);

    internal Task<bool> CanViewGroupHostAsync(
        Event eventEntity,
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.Groups.AsNoTracking().AnyAsync(
            group => group.Id == eventEntity.HostId && group.DeletedAtUtc == null &&
                (group.Privacy == GroupPrivacy.PUBLIC || dbContext.GroupMembers.Any(groupMember =>
                    groupMember.GroupId == group.Id && groupMember.UserId == userId)),
            cancellationToken);

    internal Task<bool> CanViewPageHostAsync(
        Event eventEntity,
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.Pages.AsNoTracking().AnyAsync(
            page => page.Id == eventEntity.HostId && page.DeletedAtUtc == null &&
                (page.Status == PageStatus.PUBLISHED || dbContext.PageMembers.Any(pageMember =>
                    pageMember.PageId == page.Id && pageMember.UserId == userId)),
            cancellationToken);

    internal IQueryable<Post> ApplyPublishedEventAccess(
        IQueryable<Post> activeEventPosts,
        Guid userId) =>
        activeEventPosts.Where(post => dbContext.Events.Any(eventRecord => eventRecord.Id == post.ContainerId && eventRecord.DeletedAtUtc == null && eventRecord.Status == EventStatus.PUBLISHED &&
          (eventRecord.Privacy == EventPrivacy.PUBLIC || dbContext.EventParticipants.Any(participantRecord => participantRecord.EventId == eventRecord.Id && participantRecord.UserId == userId) || dbContext.EventInvitations.Any(invitationRecord => invitationRecord.EventId == eventRecord.Id && invitationRecord.InviteeUserId == userId && invitationRecord.Status == EventInvitationStatus.PENDING) ||
           (eventRecord.HostType == EventHostType.USER && eventRecord.HostId == userId) || (eventRecord.HostType == EventHostType.GROUP && dbContext.GroupMembers.Any(hostMember => hostMember.GroupId == eventRecord.HostId && hostMember.UserId == userId && (hostMember.Role == GroupMemberRole.OWNER || hostMember.Role == GroupMemberRole.ADMIN || hostMember.Role == GroupMemberRole.MODERATOR))) ||
           (eventRecord.HostType == EventHostType.PAGE && dbContext.PageMembers.Any(hostMember => hostMember.PageId == eventRecord.HostId && hostMember.UserId == userId && (hostMember.Role == PageRole.OWNER || hostMember.Role == PageRole.ADMIN || hostMember.Role == PageRole.EDITOR))))));

    internal async Task<Dictionary<Guid, EventResponseData>> LoadResponseDataAsync(
        Guid[] eventIds,
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (eventIds.Length == 0) return [];

        var events = (await GetQueryableAsync()).AsNoTracking().Where(item => eventIds.Contains(item.Id));
        var readyCoverMedia = MediaRepository.ReadyAssets(dbContext.MediaAssets.AsNoTracking());
        var managedGroupIds = QueryManagedGroupIds(viewerUserId);
        var managedPageIds = QueryManagedPageIds(viewerUserId);
        var rows =
            from eventRecord in events
            from cover in readyCoverMedia.Where(asset => asset.Id == eventRecord.CoverMediaId).DefaultIfEmpty()
            from groupHost in dbContext.Groups.Where(groupRecord =>
                eventRecord.HostType == EventHostType.GROUP && groupRecord.Id == eventRecord.HostId).DefaultIfEmpty()
            from pageHost in dbContext.Pages.Where(page =>
                eventRecord.HostType == EventHostType.PAGE && page.Id == eventRecord.HostId).DefaultIfEmpty()
            select new
            {
                eventRecord.Id,
                eventRecord.HostType,
                eventRecord.HostId,
                GroupName = groupHost == null ? null : groupHost.Name,
                PageName = pageHost == null ? null : pageHost.Name,
                PageUsername = pageHost == null ? null : pageHost.Username,
                PageAvatarMediaId = pageHost == null ? null : pageHost.AvatarMediaId,
                CoverUrl = cover == null ? null : cover.Url,
                CanManage = viewerUserId != null && eventRecord.DeletedAtUtc == null &&
                    ((eventRecord.HostType == EventHostType.USER && eventRecord.HostId == viewerUserId) ||
                     (eventRecord.HostType == EventHostType.GROUP && managedGroupIds.Contains(eventRecord.HostId)) ||
                     (eventRecord.HostType == EventHostType.PAGE && managedPageIds.Contains(eventRecord.HostId))),
                IsHostBlocked = viewerUserId != null && eventRecord.HostType == EventHostType.USER &&
                    dbContext.BlockedUsers.Any(block =>
                        (block.BlockerUserId == viewerUserId && block.BlockedUserId == eventRecord.HostId) ||
                        (block.BlockedUserId == viewerUserId && block.BlockerUserId == eventRecord.HostId))
            };

        return await rows.ToDictionaryAsync(row => row.Id, row => new EventResponseData(
            row.HostType switch
            {
                EventHostType.GROUP => new EventHostResponse("group", row.HostId, row.GroupName ?? "Group"),
                EventHostType.PAGE => new EventHostResponse(
                    "page", row.HostId, row.PageName ?? "Page", row.PageUsername,
                    row.PageAvatarMediaId is null ? null : $"/api/pages/{row.HostId}/avatar"),
                _ => null
            },
            row.CoverUrl,
            row.CanManage,
            row.IsHostBlocked), cancellationToken);
    }

    internal async Task<IQueryable<Event>> QueryManagedEventsAsync(Guid actorUserId) =>
        (await GetQueryableAsync()).Where(eventRecord => eventRecord.DeletedAtUtc == null).Where(eventRecord => eventRecord.CreatedByUserId == actorUserId ||
            (eventRecord.HostType == EventHostType.GROUP && dbContext.GroupMembers.Any(groupMember =>
                groupMember.GroupId == eventRecord.HostId && groupMember.UserId == actorUserId &&
                (groupMember.Role == GroupMemberRole.OWNER || groupMember.Role == GroupMemberRole.ADMIN || groupMember.Role == GroupMemberRole.MODERATOR))) ||
            (eventRecord.HostType == EventHostType.PAGE && dbContext.PageMembers.Any(pageMember =>
                pageMember.PageId == eventRecord.HostId && pageMember.UserId == actorUserId &&
                (pageMember.Role == PageRole.OWNER || pageMember.Role == PageRole.ADMIN || pageMember.Role == PageRole.EDITOR))));

    internal async Task<IQueryable<Event>> QueryUpcomingEventsAsync(
        Guid actorUserId,
        DateTimeOffset currentTimeUtc) =>
        (await GetQueryableAsync()).Where(eventRecord => eventRecord.DeletedAtUtc == null).Where(eventRecord => eventRecord.StartsAtUtc >= currentTimeUtc &&
            (dbContext.EventParticipants.Any(participantRecord => participantRecord.EventId == eventRecord.Id && participantRecord.UserId == actorUserId) ||
            eventRecord.CreatedByUserId == actorUserId));

    internal async Task<IQueryable<Event>> QueryFriendsAndFollowingEventsAsync(
        Guid actorUserId,
        DateTimeOffset currentTimeUtc)
    {
        var friendUserIds = friendshipRepository.QueryFriendIds(actorUserId);

        var eventsQuery = (await GetQueryableAsync())
            .Where(eventRecord => eventRecord.DeletedAtUtc == null &&
                eventRecord.Status == EventStatus.PUBLISHED &&
                eventRecord.HostType == EventHostType.USER &&
                eventRecord.StartsAtUtc >= currentTimeUtc)
            .Where(eventRecord => friendUserIds.Contains(eventRecord.HostId) ||
                dbContext.UserFollows.Any(follow =>
                    follow.FollowerUserId == actorUserId && follow.FollowingUserId == eventRecord.HostId))
            .Where(eventRecord => eventRecord.Privacy == EventPrivacy.PUBLIC ||
                eventRecord.Participants.Any(participant => participant.UserId == actorUserId) ||
                eventRecord.Invitations.Any(invitation =>
                    invitation.InviteeUserId == actorUserId && invitation.Status == EventInvitationStatus.PENDING));

        return ExcludeBlockedUserHosts(eventsQuery, actorUserId);
    }

    internal async Task<IQueryable<Event>> QueryHistoryAsync(
        Guid actorUserId,
        DateTimeOffset currentTimeUtc)
    {
        var eventsQuery = (await GetQueryableAsync())
            .Where(eventRecord => eventRecord.DeletedAtUtc == null &&
                eventRecord.Status == EventStatus.PUBLISHED &&
                (eventRecord.EndsAtUtc ?? eventRecord.StartsAtUtc) <= currentTimeUtc &&
                eventRecord.Participants.Any(participant =>
                    participant.UserId == actorUserId && participant.Status == EventParticipantStatus.GOING));

        return ExcludeBlockedUserHosts(eventsQuery, actorUserId);
    }

    internal async Task<IQueryable<Event>> QueryDiscoverEventsAsync(
        string? searchText,
        DateTimeOffset currentTimeUtc)
    {
        var eventsQuery = (await GetQueryableAsync())
            .Where(eventRecord => eventRecord.DeletedAtUtc == null &&
                eventRecord.Status == EventStatus.PUBLISHED &&
                eventRecord.Privacy == EventPrivacy.PUBLIC &&
                eventRecord.StartsAtUtc >= currentTimeUtc);

        if (!string.IsNullOrWhiteSpace(searchText))
        {
            var normalizedSearchText = searchText.Trim().ToLower();
            eventsQuery = eventsQuery.Where(eventRecord =>
                eventRecord.Name.ToLower().Contains(normalizedSearchText) ||
                (eventRecord.Description ?? "").ToLower().Contains(normalizedSearchText) ||
                (eventRecord.LocationName ?? "").ToLower().Contains(normalizedSearchText));
        }

        return eventsQuery;
    }

    private IQueryable<Event> ExcludeBlockedUserHosts(IQueryable<Event> eventsQuery, Guid actorUserId) =>
        eventsQuery.Where(eventRecord => eventRecord.HostType != EventHostType.USER ||
            !dbContext.BlockedUsers.Any(block =>
                (block.BlockerUserId == actorUserId && block.BlockedUserId == eventRecord.HostId) ||
                (block.BlockerUserId == eventRecord.HostId && block.BlockedUserId == actorUserId)));
}
