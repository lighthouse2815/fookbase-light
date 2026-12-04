using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Mappers;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Repositories;

public sealed class UserBlockRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, UserBlock>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<List<Guid>> LoadBlockedUserIdsAsync(
        Guid actorUserId,
        Guid[] relationshipUserIds,
        CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AsNoTracking()
            .Where(block =>
                (block.BlockerUserId == actorUserId && relationshipUserIds.Contains(block.BlockedUserId)) ||
                (block.BlockedUserId == actorUserId && relationshipUserIds.Contains(block.BlockerUserId)))
            .Select(block => block.BlockerUserId == actorUserId
                ? block.BlockedUserId
                : block.BlockerUserId)
            .ToListAsync(cancellationToken);

    internal Task<HashSet<Guid>> LoadAllBlockedUserIdsAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AsNoTracking()
            .Where(block => block.BlockerUserId == userId || block.BlockedUserId == userId)
            .Select(block => block.BlockerUserId == userId
                ? block.BlockedUserId
                : block.BlockerUserId)
            .ToHashSetAsync(cancellationToken);

    internal async Task<PagedResponse<BlockedUserResponse>> LoadBlockedUsersPageAsync(
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = dbContext.BlockedUsers.AsNoTracking()
            .Where(block => block.BlockerUserId == userId);

        var total = await query.CountAsync(cancellationToken);

        var items = await query.OrderByDescending(block => block.CreatedAtUtc)
            .ThenBy(block => block.BlockedUserId)
            .Skip(offset)
            .Take(limit)
            .Select(UserBlockMapper.ProjectBlockedUserResponse)
            .ToListAsync(cancellationToken);

        return new PagedResponse<BlockedUserResponse>(items, offset, limit, total);
    }
}
