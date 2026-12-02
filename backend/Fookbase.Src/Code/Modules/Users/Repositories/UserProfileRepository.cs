using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Users.Domain.Enums;
using Fookbase.Api.Modules.Users.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Users.Repositories;

public sealed class UserProfileRepository(
    IDbContextProvider<FookbaseDbContext> dbContextProvider
) : EfCoreRepository<FookbaseDbContext, UserProfile>(dbContextProvider)
{
    internal async Task<Dictionary<Guid, AuthorDisplayIdentity>> LoadAuthorIdentitiesAsync(
        Guid[] userIds, CancellationToken cancellationToken)
    {
        if (userIds.Length == 0)
        {
            return [];
        }

        var ids = userIds.Distinct().ToArray();
        var dbContext = await GetDbContextAsync();
        if (dbContext.Database.CurrentTransaction is null &&
            ServiceProvider.GetService<AuthorDisplayCache>() is { } cache)
        {
            return await cache.LoadAsync(dbContext, ids, cancellationToken);
        }

        return await AuthorDisplayCache.QueryAsync(dbContext, ids, cancellationToken);
    }

    internal Task<UserProfile?> GetProfileForUpdateAsync(
        Guid userId,
        CancellationToken cancellationToken
    ) =>
        FindAsync(profile => profile.UserId == userId, includeDetails: false, cancellationToken: cancellationToken);

    internal async Task<UserProfileProjection?> GetProfileAsync(
        Guid userId,
        Guid? viewerUserId,
        CancellationToken cancellationToken
    ) =>
        await (await ProjectProfilesAsync(viewerUserId))
            .SingleOrDefaultAsync(profile => profile.UserId == userId, cancellationToken);

    internal async Task<(IReadOnlyList<UserProfileProjection> Items, int Total)> SearchProfilesAsync(
        string? normalizedQuery,
        int offset,
        int limit,
        Guid? viewerUserId,
        CancellationToken cancellationToken
    ){
        var profiles = await ProjectProfilesAsync(viewerUserId);
        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            profiles = profiles.Where(profile => profile.DisplayName.ToLower().Contains(normalizedQuery));
        }

        var total = await profiles.CountAsync(cancellationToken);
        var items = await profiles
            .OrderBy(profile => profile.DisplayName)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    internal async Task<Guid?> GetAvatarMediaIdAsync(
        Guid userId,
        CancellationToken cancellationToken
    ) =>
        await (await GetDbSetAsync()).AsNoTracking()
            .Where(profile => profile.UserId == userId)
            .Select(profile => profile.AvatarMediaId)
            .SingleOrDefaultAsync(cancellationToken);

    internal async Task<Guid?> GetCoverMediaIdAsync(
        Guid userId,
        CancellationToken cancellationToken
    ) =>
        await (await GetDbSetAsync()).AsNoTracking()
            .Where(profile => profile.UserId == userId)
            .Select(profile => profile.CoverMediaId)
            .SingleOrDefaultAsync(cancellationToken);

    internal async Task<IReadOnlyList<BirthdayCandidate>> GetBirthdayCandidatesAsync(
        Guid actorUserId,
        CancellationToken cancellationToken
    ){
        var dbContext = await GetDbContextAsync();
        var friendUserIds = dbContext.Friendships.AsNoTracking()
            .Where(friendship => friendship.User1Id == actorUserId || friendship.User2Id == actorUserId)
            .Select(friendship => friendship.User1Id == actorUserId ? friendship.User2Id : friendship.User1Id);

        return await (from profile in dbContext.UserProfiles.AsNoTracking()
                      join user in dbContext.Users.AsNoTracking() on profile.UserId equals user.Id
                      where friendUserIds.Contains(profile.UserId) && user.IsActive && profile.DateOfBirth.HasValue &&
                            user.PrivacySettings != null &&
                            user.PrivacySettings.BirthdayVisibility != BirthdayVisibility.ONLY_ME &&
                            !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                                (block.BlockerUserId == actorUserId && block.BlockedAccountId == profile.UserId) ||
                                (block.BlockerUserId == profile.UserId && block.BlockedAccountId == actorUserId))
                      select new BirthdayCandidate(profile.UserId, user.UserName, profile.DisplayName,
                          profile.AvatarMediaId, profile.DateOfBirth!.Value)).ToListAsync(cancellationToken);
    }

    internal Task SaveProfileChangesAsync(
        CancellationToken cancellationToken
    ) =>
        SaveChangesAsync(cancellationToken);

    internal async Task ExecuteInTransactionAsync(
        Func<Task> operation,
        CancellationToken cancellationToken
    ){
        var dbContext = await GetDbContextAsync();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await operation();
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task<IQueryable<UserProfileProjection>> ProjectProfilesAsync(
        Guid? viewerUserId
    ){
        var dbContext = await GetDbContextAsync();
        var blockedUsers = dbContext.BlockedUsers.AsNoTracking();
        var viewerBlockedUserIds = blockedUsers
            .Where(block => block.BlockerUserId == viewerUserId || block.BlockedAccountId == viewerUserId)
            .Select(block => block.BlockerUserId == viewerUserId ? block.BlockedAccountId : block.BlockerUserId);
        var visibleProfiles = dbContext.UserProfiles.AsNoTracking()
            .Where(profile => viewerUserId == null || !viewerBlockedUserIds.Contains(profile.UserId));
        var visibleActiveUserIds = visibleProfiles.Where(profile => profile.User.IsActive).Select(profile => profile.UserId);

        var follows = dbContext.UserFollows.AsNoTracking();
        var unblockedFollows = follows.Where(follow => !blockedUsers.Any(block =>
            (block.BlockerUserId == follow.FollowerUserId && block.BlockedAccountId == follow.FollowingUserId) ||
            (block.BlockerUserId == follow.FollowingUserId && block.BlockedAccountId == follow.FollowerUserId)));
        var pendingFriendRequests = dbContext.FriendRequests.AsNoTracking()
            .Where(request => request.Status == FriendRequestStatus.PENDING);

        return visibleProfiles.Select(profile => new UserProfileProjection
        {
            UserId = profile.UserId,
            Username = profile.User.UserName,
            DisplayName = profile.DisplayName,
            Bio = profile.Bio,
            AvatarMediaId = profile.AvatarMediaId,
            CoverMediaId = profile.CoverMediaId,
            DateOfBirth = profile.DateOfBirth,
            BirthdayVisibility = profile.User.PrivacySettings == null
                ? BirthdayVisibility.ONLY_ME
                : profile.User.PrivacySettings.BirthdayVisibility,
            CurrentCity = profile.CurrentCity,
            Hometown = profile.Hometown,
            Workplace = profile.Workplace,
            Education = profile.Education,
            Website = profile.Website,
            CreatedAt = profile.CreatedAt,
            FollowerCount = unblockedFollows.Count(follow =>
                follow.FollowingUserId == profile.UserId && visibleActiveUserIds.Contains(follow.FollowerUserId)),
            FollowingCount = unblockedFollows.Count(follow =>
                follow.FollowerUserId == profile.UserId && visibleActiveUserIds.Contains(follow.FollowingUserId)),
            IsFollowing = viewerUserId == null ? null : follows.Any(follow =>
                follow.FollowerUserId == viewerUserId && follow.FollowingUserId == profile.UserId),
            IsFollowedBy = viewerUserId == null ? null : follows.Any(follow =>
                follow.FollowerUserId == profile.UserId && follow.FollowingUserId == viewerUserId),
            FriendshipState = viewerUserId == null ? null :
                profile.UserId == viewerUserId ? "self" :
                dbContext.Friendships.AsNoTracking().Any(friendship =>
                    (friendship.User1Id == viewerUserId && friendship.User2Id == profile.UserId) ||
                    (friendship.User1Id == profile.UserId && friendship.User2Id == viewerUserId)) ? "friends" :
                pendingFriendRequests.Any(request =>
                    request.SenderUserId == viewerUserId && request.ReceiverUserId == profile.UserId) ? "request_sent" :
                pendingFriendRequests.Any(request =>
                    request.SenderUserId == profile.UserId && request.ReceiverUserId == viewerUserId) ? "request_received" : "none"
        });
    }

    internal sealed class UserProfileProjection
    {
        public Guid UserId { get; init; }
        public string? Username { get; init; }
        public string DisplayName { get; init; } = null!;
        public string? Bio { get; init; }
        public Guid? AvatarMediaId { get; init; }
        public Guid? CoverMediaId { get; init; }
        public DateOnly? DateOfBirth { get; init; }
        public BirthdayVisibility BirthdayVisibility { get; init; }
        public string? CurrentCity { get; init; }
        public string? Hometown { get; init; }
        public string? Workplace { get; init; }
        public string? Education { get; init; }
        public string? Website { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public int FollowerCount { get; init; }
        public int FollowingCount { get; init; }
        public bool? IsFollowing { get; init; }
        public bool? IsFollowedBy { get; init; }
        public string? FriendshipState { get; init; }
    }

    internal sealed record BirthdayCandidate(
        Guid UserId,
        string? Username,
        string DisplayName,
        Guid? AvatarMediaId,
        DateOnly DateOfBirth);
}
