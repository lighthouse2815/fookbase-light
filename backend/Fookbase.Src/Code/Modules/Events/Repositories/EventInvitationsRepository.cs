using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Events.DTOs.Responses;
using Fookbase.Api.Modules.Events.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Events.Repositories;

public sealed class EventInvitationsRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, EventInvitation>(fookbaseDbContextProvider)
{
    internal async Task<EventPageResponse<EventInvitation>> LoadReceivedPageAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var invitationsQuery = (await GetQueryableAsync()).AsNoTracking()
            .Where(invitationRecord =>
                invitationRecord.InviteeUserId == actorUserId &&
                invitationRecord.Status == EventInvitationStatus.PENDING);

        var totalCount = await invitationsQuery.CountAsync(cancellationToken);

        var eventInvitations = await invitationsQuery
            .OrderByDescending(invitationRecord => invitationRecord.CreatedAtUtc)
            .ThenByDescending(invitationRecord => invitationRecord.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return new EventPageResponse<EventInvitation>(
            eventInvitations,
            offset,
            limit,
            totalCount);
    }
}
