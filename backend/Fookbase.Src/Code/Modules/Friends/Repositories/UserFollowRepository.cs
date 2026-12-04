using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Repositories;

public sealed class UserFollowRepository(FookbaseDbContext dbContext)
{
    internal Task<HashSet<Guid>> LoadFollowedUserIdsAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.UserFollows.AsNoTracking()
            .Where(follow => follow.FollowerUserId == userId &&
                !dbContext.BlockedUsers.Any(block =>
                    (block.BlockerUserId == userId && block.BlockedUserId == follow.FollowingUserId) ||
                    (block.BlockerUserId == follow.FollowingUserId && block.BlockedUserId == userId)))
            .Select(follow => follow.FollowingUserId)
            .ToHashSetAsync(cancellationToken);

    internal Task<bool> IsFollowingAsync(Guid actorUserId, Guid targetUserId, CancellationToken cancellationToken) =>
        dbContext.UserFollows.AnyAsync(follow =>
                follow.FollowerUserId == actorUserId && follow.FollowingUserId == targetUserId,
                cancellationToken);

    internal Task<UserFollow?> FindFollowForUpdateAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken) =>
        dbContext.UserFollows.SingleOrDefaultAsync(item =>
            item.FollowerUserId == actorUserId && item.FollowingUserId == targetUserId,
            cancellationToken);

    internal Task<List<UserFollow>> LoadFollowsBetweenUsersAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken) =>
        dbContext.UserFollows.Where(follow =>
                (follow.FollowerUserId == firstUserId && follow.FollowingUserId == secondUserId) ||
                (follow.FollowerUserId == secondUserId && follow.FollowingUserId == firstUserId))
            .ToListAsync(cancellationToken);

    internal void AddUserFollow(UserFollow item) =>
        dbContext.UserFollows.Add(item);

    internal void RemoveUserFollow(UserFollow item) =>
        dbContext.UserFollows.Remove(item);

    internal void RemoveUserFollows(IEnumerable<UserFollow> items) =>
        dbContext.UserFollows.RemoveRange(items);

    internal async Task<(List<FollowRow> Rows, int Total)> LoadFollowPageAsync(
        Guid viewerUserId, Guid targetUserId, bool isFollowers, FollowCursor? cursor,
        int limit, CancellationToken cancellationToken, string? search)
    {
        var query =
            from follow in dbContext.UserFollows.AsNoTracking()
            join profile in dbContext.UserProfiles.AsNoTracking()
                on (isFollowers ? follow.FollowerUserId : follow.FollowingUserId) equals profile.UserId
            join user in dbContext.Users.AsNoTracking() on profile.UserId equals user.Id
            where (isFollowers ? follow.FollowingUserId : follow.FollowerUserId) == targetUserId &&
                  user.IsActive &&
                  !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                      (block.BlockerUserId == viewerUserId && block.BlockedUserId == profile.UserId) ||
                      (block.BlockerUserId == profile.UserId && block.BlockedUserId == viewerUserId))
            select new
            {
                profile.UserId,
                profile.DisplayName,
                follow.FollowedAtUtc
            };
        if (!string.IsNullOrWhiteSpace(search))
        {
            var normalized = search.Trim().ToLowerInvariant();
            query = query.Where(item => item.DisplayName.ToLower().Contains(normalized));
        }

        var total = await query.CountAsync(cancellationToken);
        if (cursor is not null)
        {
            query = query.Where(item =>
                item.FollowedAtUtc < cursor.FollowedAtUtc ||
                (item.FollowedAtUtc == cursor.FollowedAtUtc &&
                 item.UserId.CompareTo(cursor.UserId) < 0));
        }

        var rows = await query
            .OrderByDescending(item => item.FollowedAtUtc)
            .ThenByDescending(item => item.UserId)
            .Take(limit + 1)
            .Select(item => new FollowRow(item.UserId, item.DisplayName, item.FollowedAtUtc))
            .ToListAsync(cancellationToken);
        return (rows, total);
    }

    internal sealed record FollowRow(Guid UserId, string DisplayName, DateTimeOffset FollowedAtUtc);

    internal Task<FollowTarget?> FindFollowTargetAsync(Guid targetUserId, CancellationToken cancellationToken) =>
        (from user in dbContext.Users.AsNoTracking()
         join profile in dbContext.UserProfiles.AsNoTracking()
             on user.Id equals profile.UserId into profiles
         from profile in profiles.DefaultIfEmpty()
         where user.Id == targetUserId
         select new FollowTarget(user.IsActive, profile != null))
            .SingleOrDefaultAsync(cancellationToken);

    internal sealed record FollowTarget(bool IsActive, bool HasProfile);
}
