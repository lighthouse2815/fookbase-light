using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Mappers;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Repositories;

public sealed class FriendshipRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Friendship>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<List<Guid>> LoadFriendUserIdsAsync(
        Guid actorUserId,
        Guid[] relationshipUserIds,
        CancellationToken cancellationToken) =>
        dbContext.Friendships.AsNoTracking()
            .Where(friendship =>
                (friendship.User1Id == actorUserId && relationshipUserIds.Contains(friendship.User2Id)) ||
                (friendship.User2Id == actorUserId && relationshipUserIds.Contains(friendship.User1Id)))
            .Select(friendship => friendship.User1Id == actorUserId
                ? friendship.User2Id
                : friendship.User1Id)
            .ToListAsync(cancellationToken);

    internal Task<HashSet<Guid>> LoadAllFriendUserIdsAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.Friendships.AsNoTracking()
            .Where(friendship => friendship.User1Id == userId || friendship.User2Id == userId)
            .Select(friendship => friendship.User1Id == userId
                ? friendship.User2Id
                : friendship.User1Id)
            .ToHashSetAsync(cancellationToken);

    internal async Task<PagedResponse<FriendResponse>> LoadFriendsPageAsync(
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken,
        IQueryable<Guid>? matchingUserIds = null)
    {
        var query = dbContext.Friendships.AsNoTracking()
            .Where(friendship => friendship.User1Id == userId || friendship.User2Id == userId);

        if (matchingUserIds is not null)
        {
            query = query.Where(friendship => matchingUserIds.Contains(
                friendship.User1Id == userId ? friendship.User2Id : friendship.User1Id));
        }

        var total = await query.CountAsync(cancellationToken);

        var items = await query
            .OrderBy(friendship => friendship.User1Id == userId
                ? friendship.User2Id
                : friendship.User1Id)
            .Skip(offset)
            .Take(limit)
            .Select(FriendshipMapper.ProjectFriendResponse(userId))
            .ToListAsync(cancellationToken);

        return new PagedResponse<FriendResponse>(items, offset, limit, total);
    }

    internal IQueryable<Guid> QueryFriendIds(Guid userId) =>
        dbContext.Friendships.AsNoTracking()
            .Where(friendship => friendship.User1Id == userId || friendship.User2Id == userId)
            .Select(friendship => friendship.User1Id == userId
                ? friendship.User2Id
                : friendship.User1Id);
}
