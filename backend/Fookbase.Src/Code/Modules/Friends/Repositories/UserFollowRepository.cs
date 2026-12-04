using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Projections;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Profile.Common;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Repositories;

public sealed class UserFollowRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, UserFollow>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<HashSet<Guid>> LoadFollowedUserIdsAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.UserFollows.AsNoTracking()
            .Where(follow => follow.FollowerUserId == userId)
            .Select(follow => follow.FollowingUserId)
            .ToHashSetAsync(cancellationToken);

    internal async Task<(List<FollowRow> Rows, int Total)> LoadFollowPageAsync(
        Guid viewerUserId, Guid targetUserId, bool isFollowers, int offset,
        int limit, CancellationToken cancellationToken, string? search)
    {
        var normalizedSearch = search?.Trim().ToLowerInvariant() ?? string.Empty;
        var query =
            from follow in dbContext.UserFollows.AsNoTracking()
            join profile in dbContext.UserProfiles.AsNoTracking()
                on (isFollowers ? follow.FollowerUserId : follow.FollowingUserId) equals profile.UserId
            join user in dbContext.Users.AsNoTracking() on profile.UserId equals user.Id
            where (isFollowers ? follow.FollowingUserId : follow.FollowerUserId) == targetUserId &&
                  user.IsActive &&
                  (normalizedSearch.Length == 0 || profile.DisplayName.ToLower().Contains(normalizedSearch)) &&
                  !dbContext.BlockedUsers.AsNoTracking().Any(block =>
                      (block.BlockerUserId == viewerUserId && block.BlockedUserId == profile.UserId) ||
                      (block.BlockerUserId == profile.UserId && block.BlockedUserId == viewerUserId))
            select new { Profile = profile, follow.FollowedAtUtc };

        var total = await query.CountAsync(cancellationToken);

        var rows = await query
            .OrderByDescending(item => item.FollowedAtUtc)
            .ThenByDescending(item => item.Profile.UserId)
            .Skip(offset)
            .Take(limit)
            .Select(item => new FollowRow(
                item.Profile.UserId,
                item.FollowedAtUtc,
                item.Profile.DisplayName,
                (item.Profile.AvatarMedia != null &&
                 item.Profile.AvatarMedia.MediaType == MediaType.IMAGE &&
                 item.Profile.AvatarMedia.DeletedAtUtc == null
                    ? item.Profile.AvatarMedia.Url
                    : null) ?? ProfileImageUrls.DefaultAvatar(item.Profile.Gender)))
            .ToListAsync(cancellationToken);

        return (rows, total);
    }
}
