using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Events.Projections;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Events.Repositories;

public sealed class EventParticipantsRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, EventParticipant>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<Guid[]> LoadUserIdsAsync(Guid eventId, CancellationToken cancellationToken) =>
        dbContext.EventParticipants.AsNoTracking()
            .Where(participant => participant.EventId == eventId)
            .Select(participant => participant.UserId)
            .ToArrayAsync(cancellationToken);

    internal async Task<Dictionary<Guid, ParticipantSummary>> LoadSummariesAsync(
        Guid[] eventIds,
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (eventIds.Length == 0) return [];

        var participantsQuery = (await GetQueryableAsync()).AsNoTracking()
            .Where(participant => eventIds.Contains(participant.EventId));
        var counts = await participantsQuery
            .GroupBy(participant => participant.EventId)
            .Select(group => new
            {
                EventId = group.Key,
                GoingCount = group.Count(participant => participant.Status == EventParticipantStatus.GOING),
                InterestedCount = group.Count(participant => participant.Status == EventParticipantStatus.INTERESTED)
            })
            .ToDictionaryAsync(row => row.EventId, cancellationToken);
        var viewerRsvps = viewerUserId is null
            ? []
            : await participantsQuery
                .Where(participant => participant.UserId == viewerUserId)
                .Select(participant => new { participant.EventId, participant.Status, participant.RespondedAtUtc })
                .ToDictionaryAsync(row => row.EventId, cancellationToken);

        return eventIds.ToDictionary(eventId => eventId, eventId =>
        {
            var summary = counts.GetValueOrDefault(eventId);
            var viewerRsvp = viewerRsvps.GetValueOrDefault(eventId);
            return new ParticipantSummary(
                summary?.GoingCount ?? 0,
                summary?.InterestedCount ?? 0,
                viewerRsvp?.Status,
                viewerRsvp?.RespondedAtUtc);
        });
    }

    internal async Task<EventPageResponse<ParticipantRow>> LoadParticipantsAsync(
        Guid actorUserId,
        Guid eventId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var participantsQuery =
            from eventParticipant in (await GetQueryableAsync()).AsNoTracking()
            join userProfile in dbContext.UserProfiles.AsNoTracking() on eventParticipant.UserId equals userProfile.UserId
            where eventParticipant.EventId == eventId && !dbContext.BlockedUsers.Any(userBlock =>
                (userBlock.BlockerUserId == actorUserId && userBlock.BlockedUserId == eventParticipant.UserId) ||
                (userBlock.BlockerUserId == eventParticipant.UserId && userBlock.BlockedUserId == actorUserId))
            select new { Participant = eventParticipant, userProfile.DisplayName };
        var totalCount = await participantsQuery.CountAsync(cancellationToken);
        var participantRows = await participantsQuery.OrderByDescending(participantRow => participantRow.Participant.RespondedAtUtc).ThenByDescending(participantRow => participantRow.Participant.UserId).Skip(offset).Take(limit)
            .Select(participantRow => new ParticipantRow(
                participantRow.Participant,
                participantRow.DisplayName))
            .ToListAsync(cancellationToken);

        return new EventPageResponse<ParticipantRow>(
            participantRows,
            offset,
            limit,
            totalCount);
    }
}
