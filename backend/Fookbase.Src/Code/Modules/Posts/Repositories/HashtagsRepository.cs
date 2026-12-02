using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class HashtagsRepository(IDbContextProvider<FookbaseDbContext> dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Hashtag>(dbContextProvider)
{
    internal async Task<IQueryable<Post>> QueryRecentHashtagPostsAsync(DateTimeOffset start, DateTimeOffset end)
    {
        var dbContext = await GetDbContextAsync();
        return dbContext.Posts.AsNoTracking().Where(post =>
            post.CreatedAtUtc >= start && post.CreatedAtUtc < end &&
            (post.PostType == PostType.STANDARD || post.PostType == PostType.REEL));
    }

    internal async Task<List<HashtagCountResponse>> LoadTopHashtagsAsync(
        IQueryable<Post> partialDayPosts, DateOnly firstFullDay, DateOnly endOfFullDays, CancellationToken cancellationToken)
    {
        var dbContext = await GetDbContextAsync();
        var fullDays = dbContext.HashtagDailyStats.AsNoTracking()
            .Where(stats => stats.Day >= firstFullDay && stats.Day < endOfFullDays &&
                (stats.ContainerType == PostContainerType.PROFILE ||
                 (stats.ContainerType == PostContainerType.GROUP && dbContext.Groups.Any(group =>
                     group.Id == stats.ContainerId && group.DeletedAtUtc == null && group.Privacy == GroupPrivacy.PUBLIC)) ||
                 (stats.ContainerType == PostContainerType.PAGE && dbContext.Pages.Any(page =>
                     page.Id == stats.ContainerId && page.DeletedAtUtc == null && page.Status == PageStatus.PUBLISHED))))
            .Select(stats => new { stats.HashtagId, stats.PostCount });

        var partialDays = from postHashtag in dbContext.PostHashtags.AsNoTracking()
                          join post in partialDayPosts on postHashtag.PostId equals post.Id
                          select new { postHashtag.HashtagId, PostCount = 1 };

        var totals = from count in fullDays.Concat(partialDays)
                     join hashtag in dbContext.Hashtags.AsNoTracking() on count.HashtagId equals hashtag.Id
                     group count.PostCount by new { hashtag.NormalizedName, hashtag.DisplayName } into tags
                     select new { tags.Key.NormalizedName, tags.Key.DisplayName, PostCount = tags.Sum() };

        return await totals.OrderByDescending(tag => tag.PostCount).ThenBy(tag => tag.NormalizedName)
            .Take(10)
            .Select(tag => new HashtagCountResponse(tag.NormalizedName, tag.DisplayName, tag.PostCount))
            .ToListAsync(cancellationToken);
    }

    internal async Task<IQueryable<Post>> QueryPostsByHashtagAsync(string tag)
    {
        var dbContext = await GetDbContextAsync();
        return from postHashtag in dbContext.PostHashtags.AsNoTracking()
            join hashtag in dbContext.Hashtags.AsNoTracking() on postHashtag.HashtagId equals hashtag.Id
            join post in dbContext.Posts.AsNoTracking() on postHashtag.PostId equals post.Id
            where hashtag.NormalizedName == tag && post.DeletedAtUtc == null &&
                  post.ContainerType != PostContainerType.EVENT &&
                  (post.PostType == PostType.STANDARD || post.PostType == PostType.REEL)
            select post;
    }

    internal async Task<List<HashtagSearchResult>> LoadHashtagsAsync(
        string normalized,
        int limit,
        CancellationToken cancellationToken) =>
        await (await GetDbSetAsync()).AsNoTracking()
            .Where(hashtag => EF.Functions.ILike(hashtag.NormalizedName, normalized + "%"))
            .OrderBy(hashtag => hashtag.NormalizedName)
            .Take(limit)
            .Select(hashtag => new HashtagSearchResult(hashtag.NormalizedName, hashtag.DisplayName))
            .ToListAsync(cancellationToken);

    internal async Task<Dictionary<string, Hashtag>> LoadHashtagsByNameAsync(string[] names, CancellationToken cancellationToken) =>
        await (await GetDbSetAsync())
            .Where(hashtag => names.Contains(hashtag.NormalizedName))
            .ToDictionaryAsync(hashtag => hashtag.NormalizedName, cancellationToken);

    internal async Task RemovePostHashtagsAsync(IEnumerable<PostHashtag> items) =>
        (await GetDbContextAsync()).PostHashtags.RemoveRange(items);

    internal async Task AddPostHashtagAsync(PostHashtag item) =>
        (await GetDbContextAsync()).PostHashtags.Add(item);

    internal async Task<List<PostHashtag>> LoadPostHashtagsForUpdateAsync(Guid postId, CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).PostHashtags.Where(item => item.PostId == postId).ToListAsync(cancellationToken);
}
