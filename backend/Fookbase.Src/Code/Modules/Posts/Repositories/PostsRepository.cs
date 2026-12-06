using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Shared.Caching;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class PostsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Post>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<Post?> FindActivePostForUpdateAsync(Guid postId, CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Id == postId && item.DeletedAtUtc == null,
            includeDetails: false, cancellationToken: cancellationToken);

    internal async Task<int> ClearOtherPinnedPostsAsync(Guid actorUserId, Guid postId, CancellationToken cancellationToken) =>
        await dbContext.Posts
            .TagWith(CacheInvalidationInterceptor.Tag(CacheRegion.Posts))
            .Where(item => item.AuthorUserId == actorUserId &&
                item.ContainerType == PostContainerType.PROFILE &&
                item.DeletedAtUtc == null && item.Id != postId && item.IsPinned)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.IsPinned, false),
                cancellationToken);

    internal async Task<Post?> FindActivePostAsync(Guid postId, CancellationToken cancellationToken) =>
        await dbContext.Posts.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == postId && item.DeletedAtUtc == null,
            cancellationToken);

    internal async Task<List<PostMedia>> LoadPostMediaForUpdateAsync(Guid postId, CancellationToken cancellationToken) =>
        await dbContext.PostMedia.Where(x => x.PostId == postId).ToListAsync(cancellationToken);

    internal async Task<bool> HasPostMediaAsync(Guid postId, Guid mediaId, CancellationToken cancellationToken) =>
        await dbContext.PostMedia.AnyAsync(
            x => x.PostId == postId && x.MediaId == mediaId, cancellationToken);

    internal async Task<Dictionary<Guid, PostStatsSnapshot>> LoadStatsAsync(Guid[] postIds, CancellationToken cancellationToken)
    {
        if (dbContext.Database.CurrentTransaction is null &&
            ServiceProvider.GetService<PostStatsReadCache>() is { } cache)
        {
            return await cache.GetAsync(postIds, cancellationToken);
        }

        return await PostStatsReadCache.QueryAsync(dbContext, postIds, cancellationToken);
    }

    internal async Task<Dictionary<Guid, string>> LoadViewerReactionsAsync(
        Guid[] postIds,
        Guid viewerUserId,
        CancellationToken cancellationToken) =>
        await dbContext.PostReactions.AsNoTracking()
            .Where(reaction => postIds.Contains(reaction.PostId) && reaction.UserId == viewerUserId)
            .ToDictionaryAsync(
                reaction => reaction.PostId,
                reaction => reaction.Type.ToString().ToLowerInvariant(),
                cancellationToken);

    internal async Task<HashSet<Guid>> LoadSavedPostIdsAsync(
        Guid[] postIds,
        Guid viewerUserId,
        CancellationToken cancellationToken) =>
        await dbContext.PostSaves.AsNoTracking()
            .Where(save => postIds.Contains(save.PostId) && save.UserId == viewerUserId)
            .Select(save => save.PostId)
            .ToHashSetAsync(cancellationToken);

    internal async Task<List<PostMedia>> LoadAttachmentsAsync(Guid[] postIds, CancellationToken cancellationToken) =>
        await dbContext.PostMedia.AsNoTracking()
            .Where(x => postIds.Contains(x.PostId)).OrderBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);

    internal IQueryable<PostMention> QueryPostMentions(Guid[] postIds) =>
        dbContext.PostMentions.AsNoTracking()
            .Where(mention => postIds.Contains(mention.PostId));

    internal async Task<Dictionary<Guid, string>> LoadMentionedProfilesAsync(
        Guid[] mentionedUserIds,
        CancellationToken cancellationToken) =>
        await dbContext.UserProfiles.AsNoTracking()
            .Where(profile => mentionedUserIds.Contains(profile.UserId))
            .Select(profile => new { profile.UserId, profile.DisplayName })
            .ToDictionaryAsync(profile => profile.UserId, profile => profile.DisplayName, cancellationToken);

    internal IQueryable<Page> QueryPages(Guid[] pageIds) =>
        dbContext.Pages.AsNoTracking().Where(page => pageIds.Contains(page.Id) && page.DeletedAtUtc == null);

    internal IQueryable<Post> QueryPosts() =>
        dbContext.Posts.AsNoTracking();

    internal Task<List<Post>> LoadMemoryPostsAsync(
        Guid ownerUserId,
        DateOnly today,
        CancellationToken cancellationToken) =>
        QueryPosts()
            .Where(post =>
                post.AuthorUserId == ownerUserId &&
                post.ContainerType == PostContainerType.PROFILE &&
                post.PostType == PostType.STANDARD &&
                post.DeletedAtUtc == null &&
                post.CreatedAtUtc.Year < today.Year &&
                post.CreatedAtUtc.Month == today.Month &&
                post.CreatedAtUtc.Day == today.Day)
            .OrderByDescending(post => post.CreatedAtUtc)
            .ToListAsync(cancellationToken);

    internal async Task<(List<Post> Posts, int Total)> LoadEventPostsPageAsync(
        Guid eventId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var postsQuery = (await GetQueryableAsync()).AsNoTracking()
            .Where(post => post.ContainerType == PostContainerType.EVENT &&
                post.ContainerId == eventId && post.DeletedAtUtc == null);
        var totalCount = await postsQuery.CountAsync(cancellationToken);
        var posts = await postsQuery
            .OrderByDescending(post => post.CreatedAtUtc)
            .ThenByDescending(post => post.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);

        return (posts, totalCount);
    }

    internal async Task<Event?> FindEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        await dbContext.Events.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == eventId, cancellationToken);

    internal Task<bool> ActivePostExistsAsync(Guid postId, CancellationToken cancellationToken) =>
        this.AnyAsync(post => post.Id == postId && post.DeletedAtUtc == null, cancellationToken: cancellationToken);
}
