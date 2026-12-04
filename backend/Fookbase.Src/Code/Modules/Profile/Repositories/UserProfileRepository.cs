using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Modules.Profile.Entities;
using Fookbase.Api.Modules.Profile.Projections;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Profile.Repositories;

public sealed class UserProfileRepository(
    FookbaseDbContextProvider dbContextProvider,
    FriendshipRepository friendships
) : EfCoreRepository<FookbaseDbContext, UserProfile>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal async Task<Dictionary<Guid, AuthorDisplayIdentity>> LoadAuthorIdentitiesAsync(
        IEnumerable<Guid> userIds,
        CancellationToken cancellationToken,
        Guid? viewerUserId = null,
        bool includeUsersBlockedByViewer = false)
    {
        var ids = userIds.Distinct().ToArray();
        if (ids.Length == 0)
        {
            return [];
        }

        var profiles = viewerUserId is Guid viewerId
            ? QueryVisibleProfiles(viewerId, includeUsersBlockedByViewer)
            : dbContext.UserProfiles.AsNoTracking();

        return await profiles.Where(profile => ids.Contains(profile.UserId))
            .Select(profile => new
            {
                profile.UserId,
                profile.DisplayName,
                profile.Gender,
                AvatarUrl = profile.AvatarMedia != null &&
                    profile.AvatarMedia.MediaType == MediaType.IMAGE && profile.AvatarMedia.DeletedAtUtc == null
                    ? profile.AvatarMedia.Url : null
            })
            .ToDictionaryAsync(row => row.UserId, row => new AuthorDisplayIdentity(
                row.UserId,
                row.DisplayName,
                row.AvatarUrl ?? ProfileImageUrls.DefaultAvatar(row.Gender)), cancellationToken);
    }

    internal IQueryable<Guid> QueryVisibleUserIdsByDisplayName(Guid viewerUserId, string search)
    {
        var normalized = search.Trim().ToLowerInvariant();
        
        return QueryVisibleProfiles(viewerUserId)
            .Where(profile => profile.DisplayName.ToLower().Contains(normalized))
            .Select(profile => profile.UserId);
    }

    private IQueryable<UserProfile> QueryVisibleProfiles(Guid viewerUserId, bool includeUsersBlockedByViewer = false) =>
        dbContext.UserProfiles.AsNoTracking().Where(profile =>
            profile.User.IsActive && !dbContext.BlockedUsers.Any(block =>
                (!includeUsersBlockedByViewer && block.BlockerUserId == viewerUserId && block.BlockedUserId == profile.UserId) ||
                (block.BlockerUserId == profile.UserId && block.BlockedUserId == viewerUserId)));

    internal async Task<UserProfileProjection?> GetProfileAsync(
        Guid userId,
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        var blockedUsers = dbContext.BlockedUsers.AsNoTracking();

        var profiles = dbContext.UserProfiles.AsNoTracking()
            .Select(profile => new
            {
                Profile = profile,
                IsBlocked = viewerUserId != null && blockedUsers.Any(block =>
                    (block.BlockerUserId == viewerUserId && block.BlockedUserId == profile.UserId) ||
                    (block.BlockerUserId == profile.UserId && block.BlockedUserId == viewerUserId))
            });

        var visibleActiveUserIds = profiles
            .Where(row => !row.IsBlocked && row.Profile.User.IsActive)
            .Select(row => row.Profile.UserId);

        var follows = dbContext.UserFollows.AsNoTracking();
        var followers = follows.Where(follow => follow.FollowingUserId == userId);
        var following = follows.Where(follow => follow.FollowerUserId == userId);

        var visibleFollowers = followers.Where(follow => visibleActiveUserIds.Contains(follow.FollowerUserId));
        var visibleFollowing = following.Where(follow => visibleActiveUserIds.Contains(follow.FollowingUserId));

        var pendingRequests = dbContext.FriendRequests.AsNoTracking()
            .Where(request => request.Status == FriendRequestStatus.PENDING &&
                ((request.SenderUserId == viewerUserId && request.ReceiverUserId == userId) ||
                 (request.SenderUserId == userId && request.ReceiverUserId == viewerUserId)))
            .OrderBy(request => request.Id);

        var friendships = dbContext.Friendships.AsNoTracking()
            .Where(friendship =>
                (friendship.User1Id == viewerUserId && friendship.User2Id == userId) ||
                (friendship.User1Id == userId && friendship.User2Id == viewerUserId));

        var query =
            from row in profiles
            where row.Profile.UserId == userId
            from pendingRequest in pendingRequests.Take(1).DefaultIfEmpty()
            let profile = row.Profile
            let isActive = profile.User.IsActive
            let canView = isActive && !row.IsBlocked
            let canViewRelationships = canView && viewerUserId != null
            let isOwner = profile.UserId == viewerUserId
            let isFriend = friendships.Any()
            let privacySettings = profile.User.PrivacySettings
            let avatar = profile.AvatarMedia
            let cover = profile.CoverMedia
            let avatarUrl = (avatar != null && avatar.MediaType == MediaType.IMAGE && avatar.DeletedAtUtc == null
                ? avatar.Url : null) ?? ProfileImageUrls.DefaultAvatar(profile.Gender)
            let coverUrl = (cover != null && cover.MediaType == MediaType.IMAGE && cover.DeletedAtUtc == null
                ? cover.Url : null) ?? ProfileImageUrls.DefaultCover
            let canViewBirthday = canViewRelationships && (isOwner || privacySettings != null &&
                (privacySettings.BirthdayVisibility == BirthdayVisibility.PUBLIC ||
                 privacySettings.BirthdayVisibility == BirthdayVisibility.FRIENDS && isFriend))
            let dateOfBirth = canViewBirthday ? (DateOnly?)profile.DateOfBirth : null
            let followerCount = canView ? visibleFollowers.Count() : 0
            let followingCount = canView ? visibleFollowing.Count() : 0
            let isFollowing = canViewRelationships
                ? (bool?)followers.Any(follow => follow.FollowerUserId == viewerUserId) : null
            let isFollowedBy = canViewRelationships
                ? (bool?)following.Any(follow => follow.FollowingUserId == viewerUserId) : null
            let friendshipState = !canViewRelationships ? null :
                isOwner ? "self" :
                isFriend ? "friends" :
                pendingRequest == null ? "none" :
                pendingRequest.SenderUserId == viewerUserId ? "request_sent" : "request_received"
            select new UserProfileProjection
            {
                UserId = profile.UserId,
                IsBlocked = row.IsBlocked,
                IsActive = isActive,
                DisplayName = profile.DisplayName,
                Bio = profile.Bio,
                AvatarUrl = avatarUrl,
                CoverUrl = coverUrl,
                DateOfBirth = dateOfBirth,
                CurrentCity = profile.CurrentCity,
                Hometown = profile.Hometown,
                Workplace = profile.Workplace,
                Education = profile.Education,
                Website = profile.Website,
                CreatedAt = profile.CreatedAt,
                FollowerCount = followerCount,
                FollowingCount = followingCount,
                IsFollowing = isFollowing,
                IsFollowedBy = isFollowedBy,
                FriendshipState = friendshipState,
                RequestId = canViewRelationships && !isOwner && !isFriend && pendingRequest != null
                    ? pendingRequest.Id
                    : null
            };

        return await query.SingleOrDefaultAsync(cancellationToken);
    }

    internal async Task<IReadOnlyList<BirthdayCandidate>> GetBirthdayCandidatesAsync(
        Guid actorUserId,
        CancellationToken cancellationToken)
    {
        var friendUserIds = friendships.QueryFriendIds(actorUserId);

        return await dbContext.UserProfiles.AsNoTracking()
            .Where(profile => friendUserIds.Contains(profile.UserId))
            .Where(profile => profile.User.IsActive)
            .Where(profile => profile.User.PrivacySettings!.BirthdayVisibility == BirthdayVisibility.FRIENDS ||
                              profile.User.PrivacySettings!.BirthdayVisibility == BirthdayVisibility.PUBLIC)
            .Select(profile => new BirthdayCandidate(
                profile.UserId,
                profile.DisplayName,
                (profile.AvatarMedia != null &&
                profile.AvatarMedia.MediaType == MediaType.IMAGE &&
                profile.AvatarMedia.DeletedAtUtc == null ?
                profile.AvatarMedia.Url : null) ?? ProfileImageUrls.DefaultAvatar(profile.Gender),
                profile.DateOfBirth))
            .ToListAsync(cancellationToken);
    }
}
