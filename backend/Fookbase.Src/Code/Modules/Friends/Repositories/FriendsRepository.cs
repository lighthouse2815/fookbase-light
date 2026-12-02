using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Domain.ValueObjects;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Users.Domain.Enums;
using Fookbase.Api.Modules.Users.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Repositories;

public sealed class FriendsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, FriendRequest>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal IQueryable<FriendRequest> QueryPendingRequests(Guid actorUserId, Guid[] relationshipUserIds) =>
        dbContext.FriendRequests.AsNoTracking()
            .Where(request =>
                request.Status == FriendRequestStatus.PENDING &&
                ((request.SenderUserId == actorUserId && relationshipUserIds.Contains(request.ReceiverUserId)) ||
                 (request.ReceiverUserId == actorUserId && relationshipUserIds.Contains(request.SenderUserId))));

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

    internal Task<List<Guid>> LoadBlockedUserIdsAsync(
        Guid actorUserId,
        Guid[] relationshipUserIds,
        CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AsNoTracking()
            .Where(block =>
                (block.BlockerUserId == actorUserId && relationshipUserIds.Contains(block.BlockedAccountId)) ||
                (block.BlockedAccountId == actorUserId && relationshipUserIds.Contains(block.BlockerUserId)))
            .Select(block => block.BlockerUserId == actorUserId
                ? block.BlockedAccountId
                : block.BlockerUserId)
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

    internal Task<HashSet<Guid>> LoadAllBlockedUserIdsAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AsNoTracking()
            .Where(block => block.BlockerUserId == userId || block.BlockedAccountId == userId)
            .Select(block => block.BlockerUserId == userId
                ? block.BlockedAccountId
                : block.BlockerUserId)
            .ToHashSetAsync(cancellationToken);

    internal Task<HashSet<Guid>> LoadFollowedUserIdsAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.UserFollows.AsNoTracking()
            .Where(follow => follow.FollowerUserId == userId &&
                !dbContext.BlockedUsers.Any(block =>
                    (block.BlockerUserId == userId && block.BlockedAccountId == follow.FollowingUserId) ||
                    (block.BlockerUserId == follow.FollowingUserId && block.BlockedAccountId == userId)))
            .Select(follow => follow.FollowingUserId)
            .ToHashSetAsync(cancellationToken);

    internal Task<FriendRequest?> FindRequestSnapshotAsync(Guid requestId, CancellationToken cancellationToken) =>
        dbContext.FriendRequests.AsNoTracking()
            .SingleOrDefaultAsync(request => request.Id == requestId, cancellationToken);

    internal Task<FriendRequest> GetRequestForUpdateAsync(Guid requestId, CancellationToken cancellationToken) =>
        dbContext.FriendRequests.SingleAsync(
            item => item.Id == requestId,
            cancellationToken);

    internal Task<Friendship?> FindFriendshipForUpdateAsync(UserPair pair, CancellationToken cancellationToken) =>
        dbContext.Friendships.SingleOrDefaultAsync(
            item => item.User1Id == pair.UserId1 && item.User2Id == pair.UserId2,
            cancellationToken);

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

    internal Task<bool> HasBlockFromUserAsync(Guid actorUserId, Guid blockedUserId, CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AnyAsync(
                block => block.BlockerUserId == actorUserId && block.BlockedAccountId == blockedUserId,
                cancellationToken);

    internal Task<List<UserFollow>> LoadFollowsBetweenUsersAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken) =>
        dbContext.UserFollows.Where(follow =>
                (follow.FollowerUserId == actorUserId && follow.FollowingUserId == blockedUserId) ||
                (follow.FollowerUserId == blockedUserId && follow.FollowingUserId == actorUserId))
            .ToListAsync(cancellationToken);

    internal Task<List<FriendRequest>> LoadPendingRequestsAsync(UserPair pair, CancellationToken cancellationToken) =>
        dbContext.FriendRequests
            .Where(request =>
                request.User1Id == pair.UserId1 &&
                request.User2Id == pair.UserId2 &&
                request.Status == FriendRequestStatus.PENDING)
            .ToListAsync(cancellationToken);

    internal Task<BlockedUser?> FindBlockForUpdateAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.SingleOrDefaultAsync(
            item => item.BlockerUserId == actorUserId && item.BlockedAccountId == blockedUserId,
            cancellationToken);

    internal IQueryable<Friendship> QueryUserFriendships(Guid userId) =>
        dbContext.Friendships.AsNoTracking()
            .Where(friendship => friendship.User1Id == userId || friendship.User2Id == userId);

    internal IQueryable<BlockedUser> QueryBlocksByUser(Guid userId) =>
        dbContext.BlockedUsers.AsNoTracking()
            .Where(block => block.BlockerUserId == userId);

    internal Task<FriendRequest?> FindPendingRequestAsync(UserPair pair, CancellationToken cancellationToken) =>
        dbContext.FriendRequests.AsNoTracking()
            .SingleOrDefaultAsync(
                request =>
                    request.User1Id == pair.UserId1 &&
                    request.User2Id == pair.UserId2 &&
                    request.Status == FriendRequestStatus.PENDING,
                cancellationToken);

    internal IQueryable<FriendRequest> QueryRequestsForUser(bool incoming, Guid userId) =>
        dbContext.FriendRequests.AsNoTracking()
            .Where(request =>
                request.Status == FriendRequestStatus.PENDING &&
                (incoming
                    ? request.ReceiverUserId == userId
                    : request.SenderUserId == userId));

    internal IQueryable<Guid> QueryFriendIds(Guid userId) =>
        dbContext.Friendships.AsNoTracking()
            .Where(friendship => friendship.User1Id == userId || friendship.User2Id == userId)
            .Select(friendship => friendship.User1Id == userId
                ? friendship.User2Id
                : friendship.User1Id);

    internal Task<bool> IsBlockedAsync(Guid firstUserId, Guid secondUserId, CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AnyAsync(
            block =>
                (block.BlockerUserId == firstUserId && block.BlockedAccountId == secondUserId) ||
                (block.BlockerUserId == secondUserId && block.BlockedAccountId == firstUserId),
            cancellationToken);

    internal Task<bool> FriendshipExistsAsync(UserPair pair, CancellationToken cancellationToken) =>
        dbContext.Friendships.AnyAsync(
            friendship =>
                friendship.User1Id == pair.UserId1 && friendship.User2Id == pair.UserId2,
            cancellationToken);

    internal Task<bool> PendingRequestExistsAsync(UserPair pair, CancellationToken cancellationToken) =>
        dbContext.FriendRequests.AnyAsync(
            request =>
                request.User1Id == pair.UserId1 &&
                request.User2Id == pair.UserId2 &&
                request.Status == FriendRequestStatus.PENDING,
            cancellationToken);

    internal Task<bool> VisibleProfileExistsAsync(Guid ownerUserId, Guid viewerUserId, CancellationToken cancellationToken) =>
        (from user in dbContext.Users.AsNoTracking()
         join profile in dbContext.UserProfiles.AsNoTracking() on user.Id equals profile.UserId
         where user.Id == ownerUserId && user.IsActive &&
               !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                   (block.BlockerUserId == viewerUserId && block.BlockedAccountId == ownerUserId) ||
                   (block.BlockerUserId == ownerUserId && block.BlockedAccountId == viewerUserId))
         select user.Id).AnyAsync(cancellationToken);

    internal Task<UserPrivacySettings?> FindPrivacySettingsAsync(Guid ownerUserId, CancellationToken cancellationToken) =>
        dbContext.UserPrivacySettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.UserId == ownerUserId, cancellationToken);

    internal Task<FriendRequestPolicy?> FindFriendRequestPolicyAsync(
        Guid receiverUserId,
        CancellationToken cancellationToken) =>
        dbContext.UserPrivacySettings.AsNoTracking()
            .Where(settings => settings.UserId == receiverUserId)
            .Select(settings => (FriendRequestPolicy?)settings.FriendRequestPolicy)
            .SingleOrDefaultAsync(cancellationToken);

    internal void AddFriendship(Friendship item) =>
        dbContext.Friendships.Add(item);

    internal IQueryable<UserFollow> QueryUserFollowsForUpdate() =>
        dbContext.UserFollows;

    internal void AddUserFollow(UserFollow item) =>
        dbContext.UserFollows.Add(item);

    internal void RemoveFriendship(Friendship item) =>
        dbContext.Friendships.Remove(item);

    internal void RemoveUserFollow(UserFollow item) =>
        dbContext.UserFollows.Remove(item);

    internal void AddBlockedUser(BlockedUser item) =>
        dbContext.BlockedUsers.Add(item);

    internal void RemoveUserFollows(IEnumerable<UserFollow> items) =>
        dbContext.UserFollows.RemoveRange(items);

    internal void RemoveBlockedUser(BlockedUser item) =>
        dbContext.BlockedUsers.Remove(item);

    internal Task<int> LockRelationshipPairAsync(string pairKey, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({pairKey}, 0))", cancellationToken);

    internal async Task<(List<FollowRow> Rows, int Total)> LoadFollowPageAsync(
        Guid viewerUserId, Guid targetUserId, bool isFollowers, FollowCursor? cursor,
        int limit, CancellationToken cancellationToken)
    {
        var query =
            from follow in dbContext.UserFollows.AsNoTracking()
            join profile in dbContext.UserProfiles.AsNoTracking()
                on (isFollowers ? follow.FollowerUserId : follow.FollowingUserId) equals profile.UserId
            join user in dbContext.Users.AsNoTracking() on profile.UserId equals user.Id
            where (isFollowers ? follow.FollowingUserId : follow.FollowerUserId) == targetUserId &&
                  user.IsActive &&
                  !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                      (block.BlockerUserId == viewerUserId && block.BlockedAccountId == profile.UserId) ||
                      (block.BlockerUserId == profile.UserId && block.BlockedAccountId == viewerUserId))
            select new
            {
                profile.UserId,
                Username = user.UserName,
                profile.DisplayName,
                profile.AvatarMediaId,
                follow.FollowedAtUtc
            };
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
            .Select(item => new FollowRow(item.UserId, item.Username, item.DisplayName, item.AvatarMediaId, item.FollowedAtUtc))
            .ToListAsync(cancellationToken);
        return (rows, total);
    }

    internal sealed record FollowRow(Guid UserId, string? Username, string DisplayName, Guid? AvatarMediaId, DateTimeOffset FollowedAtUtc);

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
