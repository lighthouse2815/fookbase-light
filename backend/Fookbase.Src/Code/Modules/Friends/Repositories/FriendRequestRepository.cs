using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Projections;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Repositories;

public sealed class FriendRequestRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, FriendRequest>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal async Task<List<PendingRequestRow>> LoadPendingRequestRowsAsync(
        Guid actorUserId,
        Guid[] relationshipUserIds,
        CancellationToken cancellationToken)
    {
        var query = await GetQueryableAsync();
        return await query.AsNoTracking()
            .Where(UserPair.MatchesPendingFriendRequest(actorUserId, relationshipUserIds))
            .Select(request => new PendingRequestRow(request.Id, request.SenderUserId, request.ReceiverUserId))
            .ToListAsync(cancellationToken);
    }

    internal async Task<(List<FriendRequest> Requests, int Total)> LoadRequestPageAsync(
        bool incoming,
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = dbContext.FriendRequests.AsNoTracking()
            .Where(request =>
                request.Status == FriendRequestStatus.PENDING &&
                (incoming ? request.ReceiverUserId == userId : request.SenderUserId == userId));

        var total = await query.CountAsync(cancellationToken);

        var requests = await query.OrderByDescending(request => request.CreatedAtUtc)
            .ThenBy(request => request.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return (requests, total);
    }
}
