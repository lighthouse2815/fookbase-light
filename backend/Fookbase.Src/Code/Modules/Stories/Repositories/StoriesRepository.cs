using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Users.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Stories.Repositories;

public sealed class StoriesRepository(IDbContextProvider<FookbaseDbContext> dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Story>(dbContextProvider)
{
    internal async Task<List<Story>> LoadVisibleActiveStoriesAsync(
        DateTimeOffset now,
        Guid[] authorIds,
        Guid viewerUserId,
        IReadOnlySet<Guid> blockedUserIds,
        IReadOnlySet<Guid> friendUserIds,
        CancellationToken cancellationToken) =>
        await (await GetDbSetAsync()).AsNoTracking()
            .Where(story =>
                story.DeletedAtUtc == null &&
                story.ExpiresAtUtc > now &&
                authorIds.Contains(story.AuthorUserId) &&
                (story.AuthorUserId == viewerUserId ||
                 (!blockedUserIds.Contains(story.AuthorUserId) &&
                  friendUserIds.Contains(story.AuthorUserId) &&
                  (story.Privacy == PostPrivacy.PUBLIC || story.Privacy == PostPrivacy.FRIENDS))))
            .OrderBy(story => story.CreatedAtUtc)
            .ThenBy(story => story.Id)
            .ToListAsync(cancellationToken);

    internal async Task<Story?> FindStoryAsync(Guid storyId, CancellationToken cancellationToken) =>
        await (await GetDbSetAsync()).AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == storyId,
            cancellationToken);

    internal async Task<Story?> FindActiveStoryAsync(Guid storyId, CancellationToken cancellationToken) =>
        await (await GetDbSetAsync()).AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == storyId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<Story?> FindStoryForUpdateAsync(Guid storyId, CancellationToken cancellationToken) =>
        FindAsync(item => item.Id == storyId, includeDetails: false, cancellationToken: cancellationToken);

    internal async Task<IQueryable<Story>> QueryArchivedStoriesAsync(Guid actorUserId, DateTimeOffset now) =>
        (await GetDbSetAsync()).AsNoTracking()
            .Where(story =>
                story.AuthorUserId == actorUserId &&
                story.DeletedAtUtc == null &&
                story.ExpiresAtUtc <= now);

    internal async Task<Dictionary<Guid, MediaAsset>> LoadMediaAsync(Guid[] mediaIds, CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).MediaAssets.AsNoTracking()
            .Where(asset => mediaIds.Contains(asset.Id) && asset.Status == MediaStatus.READY &&
                            asset.DeletedAtUtc == null)
            .ToDictionaryAsync(asset => asset.Id, cancellationToken);

    internal async Task<IQueryable<UserProfile>> QueryUserProfilesAsync(IReadOnlyCollection<Guid> userIds) =>
        (await GetDbContextAsync()).UserProfiles.AsNoTracking()
            .Where(profile => userIds.Contains(profile.UserId));
}
