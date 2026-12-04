using Fookbase.Api.Modules.Friends.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Repositories;

public sealed class UserBlockRepository(FookbaseDbContext dbContext)
{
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

    internal Task<bool> HasBlockFromUserAsync(Guid actorUserId, Guid blockedUserId, CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AnyAsync(
                block => block.BlockerUserId == actorUserId && block.BlockedUserId == blockedUserId,
                cancellationToken);

    internal Task<UserBlock?> FindBlockForUpdateAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.SingleOrDefaultAsync(
            item => item.BlockerUserId == actorUserId && item.BlockedUserId == blockedUserId,
            cancellationToken);

    internal IQueryable<UserBlock> QueryBlocksByUser(Guid userId) =>
        dbContext.BlockedUsers.AsNoTracking()
            .Where(block => block.BlockerUserId == userId);

    internal Task<bool> IsBlockedAsync(Guid firstUserId, Guid secondUserId, CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AnyAsync(
            block =>
                (block.BlockerUserId == firstUserId && block.BlockedUserId == secondUserId) ||
                (block.BlockerUserId == secondUserId && block.BlockedUserId == firstUserId),
            cancellationToken);

    internal void AddBlockedUser(UserBlock item) =>
        dbContext.BlockedUsers.Add(item);

    internal void RemoveBlockedUser(UserBlock item) =>
        dbContext.BlockedUsers.Remove(item);
}
