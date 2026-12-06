using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class HashtagsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Hashtag>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal IQueryable<Post> QueryRecentHashtagPosts(DateTimeOffset start, DateTimeOffset end)
    {
        return dbContext.Posts.AsNoTracking().Where(post =>
            post.CreatedAtUtc >= start && post.CreatedAtUtc < end &&
            (post.PostType == PostType.STANDARD || post.PostType == PostType.REEL));
    }

    internal Task<List<HashtagCountResponse>> LoadTopHashtagsAsync(
        IQueryable<Post> publicPosts, CancellationToken cancellationToken)
    {
        var totals = from postHashtag in dbContext.PostHashtags.AsNoTracking()
                     join post in publicPosts on postHashtag.PostId equals post.Id
                     join hashtag in dbContext.Hashtags.AsNoTracking() on postHashtag.HashtagId equals hashtag.Id
                     group postHashtag by new { hashtag.NormalizedName, hashtag.DisplayName } into tags
                     select new { tags.Key.NormalizedName, tags.Key.DisplayName, PostCount = tags.Count() };

        return totals.OrderByDescending(tag => tag.PostCount).ThenBy(tag => tag.NormalizedName)
            .Take(10)
            .Select(tag => new HashtagCountResponse(tag.NormalizedName, tag.DisplayName, tag.PostCount))
            .ToListAsync(cancellationToken);
    }

    internal IQueryable<Post> QueryPostsByHashtag(string tag)
    {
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
        await dbContext.Hashtags.AsNoTracking()
            .Where(hashtag => EF.Functions.ILike(hashtag.NormalizedName, normalized + "%"))
            .OrderBy(hashtag => hashtag.NormalizedName)
            .Take(limit)
            .Select(hashtag => new HashtagSearchResult(hashtag.NormalizedName, hashtag.DisplayName))
            .ToListAsync(cancellationToken);

    internal async Task<Dictionary<string, Hashtag>> LoadHashtagsByNameAsync(string[] names, CancellationToken cancellationToken) =>
        await dbContext.Hashtags
            .Where(hashtag => names.Contains(hashtag.NormalizedName))
            .ToDictionaryAsync(hashtag => hashtag.NormalizedName, cancellationToken);

    internal void RemovePostHashtags(IEnumerable<PostHashtag> items) =>
        dbContext.PostHashtags.RemoveRange(items);

    internal void AddPostHashtag(PostHashtag item) =>
        dbContext.PostHashtags.Add(item);

    internal async Task<List<PostHashtag>> LoadPostHashtagsForUpdateAsync(Guid postId, CancellationToken cancellationToken) =>
        await dbContext.PostHashtags.Where(item => item.PostId == postId).ToListAsync(cancellationToken);
}
