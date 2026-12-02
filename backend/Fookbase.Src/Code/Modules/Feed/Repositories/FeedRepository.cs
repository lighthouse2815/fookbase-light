using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Users.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Feed.Repositories;

public sealed class FeedRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Post>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal IQueryable<PostShare> QueryGroupSharesForMember(IQueryable<PostShare> shares, Guid viewerUserId) =>
        shares.Where(share =>
            share.DestinationType == PostShareDestinationType.GROUP &&
            dbContext.GroupMembers.Any(member =>
                member.GroupId == share.DestinationId && member.UserId == viewerUserId));

    internal IQueryable<PostShare> QueryFollowedPageShares(IQueryable<PostShare> shares, Guid viewerUserId) =>
        shares.Where(share =>
            share.DestinationType == PostShareDestinationType.PAGE &&
            dbContext.PageFollowers.Any(follower =>
                follower.PageId == share.DestinationId && follower.UserId == viewerUserId));

    private IQueryable<Post> QuerySourcePosts(
        Guid viewerUserId,
        DateTimeOffset lookbackStart,
        DateTimeOffset asOfUtc,
        Guid[] sourceIds) =>
        dbContext.Posts.AsNoTracking()
            .Where(post => post.AuthorUserId == viewerUserId && post.CreatedAtUtc >= lookbackStart && post.CreatedAtUtc <= asOfUtc &&
                sourceIds.Contains(post.ContainerId) && (post.ContainerType == PostContainerType.GROUP || post.ContainerType == PostContainerType.PAGE));

    internal Task<Dictionary<Guid, int>> LoadReactionEngagementAsync(
        Guid[] candidatePostIds,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken) =>
        dbContext.PostReactions.AsNoTracking()
            .Where(reaction => candidatePostIds.Contains(reaction.PostId) && reaction.CreatedAtUtc <= asOfUtc)
            .GroupBy(reaction => reaction.PostId).Select(group => new PostCount(group.Key, group.Count()))
            .ToDictionaryAsync(row => row.PostId, row => row.Count, cancellationToken);

    internal Task<Dictionary<Guid, int>> LoadCommentEngagementAsync(
        Guid[] candidatePostIds,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken) =>
        dbContext.Comments.AsNoTracking()
            .Where(comment => candidatePostIds.Contains(comment.PostId) && comment.DeletedAtUtc == null && comment.CreatedAtUtc <= asOfUtc)
            .GroupBy(comment => comment.PostId).Select(group => new PostCount(group.Key, group.Count()))
            .ToDictionaryAsync(row => row.PostId, row => row.Count, cancellationToken);

    internal Task<Dictionary<Guid, int>> LoadShareEngagementAsync(
        Guid[] candidatePostIds,
        DateTimeOffset asOfUtc,
        CancellationToken cancellationToken) =>
        dbContext.PostShares.AsNoTracking()
            .Where(share => candidatePostIds.Contains(share.OriginalPostId) && share.DeletedAtUtc == null && share.CreatedAtUtc <= asOfUtc)
            .GroupBy(share => share.OriginalPostId).Select(group => new PostCount(group.Key, group.Count()))
            .ToDictionaryAsync(row => row.PostId, row => row.Count, cancellationToken);

    internal IQueryable<UserProfile> QueryProfiles(Guid[] authorIds) =>
        dbContext.UserProfiles.AsNoTracking().Where(profile => authorIds.Contains(profile.UserId));

    internal IQueryable<Group> QueryGroups(Guid[] groupIds) =>
        dbContext.Groups.AsNoTracking()
            .Where(group => groupIds.Contains(group.Id) && group.DeletedAtUtc == null);

    internal IQueryable<Page> QueryDestinationPages(Guid[] destinationPageIds) =>
        dbContext.Pages.AsNoTracking()
            .Where(page => destinationPageIds.Contains(page.Id) && page.DeletedAtUtc == null);

    private sealed record PostCount(Guid PostId, int Count);

    internal IQueryable<Post> ApplyGroupMembership(IQueryable<Post> posts, Guid viewerUserId) =>
        posts.Where(post => post.PostType == PostType.STANDARD &&
            dbContext.GroupMembers.Any(member => member.GroupId == post.ContainerId && member.UserId == viewerUserId));

    internal IQueryable<Post> ApplyPageFollowing(IQueryable<Post> posts, Guid viewerUserId) =>
        posts.Where(post => post.PostType == PostType.STANDARD &&
            dbContext.PageFollowers.Any(follower => follower.PageId == post.ContainerId && follower.UserId == viewerUserId));

    internal Task<List<InteractionAggregate>> LoadReactionSignalsAsync(
        Guid viewerUserId,
        DateTimeOffset lookbackStart,
        DateTimeOffset asOfUtc,
        Guid[] creatorIds,
        Guid[] sourceIds,
        CancellationToken cancellationToken) =>
        (
            from reaction in dbContext.PostReactions.AsNoTracking()
            join post in dbContext.Posts.AsNoTracking() on reaction.PostId equals post.Id
            where reaction.UserId == viewerUserId && reaction.CreatedAtUtc >= lookbackStart && reaction.CreatedAtUtc <= asOfUtc &&
                  (creatorIds.Contains(post.AuthorUserId) || sourceIds.Contains(post.ContainerId))
            group reaction by new { post.AuthorUserId, post.ContainerType, post.ContainerId } into grouped
            select new InteractionAggregate(grouped.Key.AuthorUserId, grouped.Key.ContainerType, grouped.Key.ContainerId, grouped.Count()))
            .ToListAsync(cancellationToken);

    internal Task<List<InteractionAggregate>> LoadCommentSignalsAsync(
        Guid viewerUserId,
        DateTimeOffset lookbackStart,
        DateTimeOffset asOfUtc,
        Guid[] creatorIds,
        Guid[] sourceIds,
        CancellationToken cancellationToken) =>
        (
            from comment in dbContext.Comments.AsNoTracking()
            join post in dbContext.Posts.AsNoTracking() on comment.PostId equals post.Id
            where comment.AuthorUserId == viewerUserId && comment.DeletedAtUtc == null &&
                  comment.CreatedAtUtc >= lookbackStart && comment.CreatedAtUtc <= asOfUtc &&
                  (creatorIds.Contains(post.AuthorUserId) || sourceIds.Contains(post.ContainerId))
            group comment by new { post.AuthorUserId, post.ContainerType, post.ContainerId } into grouped
            select new InteractionAggregate(grouped.Key.AuthorUserId, grouped.Key.ContainerType, grouped.Key.ContainerId, grouped.Count()))
            .ToListAsync(cancellationToken);

    internal Task<List<InteractionAggregate>> LoadSaveSignalsAsync(
        Guid viewerUserId,
        DateTimeOffset lookbackStart,
        DateTimeOffset asOfUtc,
        Guid[] creatorIds,
        Guid[] sourceIds,
        CancellationToken cancellationToken) =>
        (
            from save in dbContext.PostSaves.AsNoTracking()
            join post in dbContext.Posts.AsNoTracking() on save.PostId equals post.Id
            where save.UserId == viewerUserId && save.SavedAtUtc >= lookbackStart && save.SavedAtUtc <= asOfUtc &&
                  (creatorIds.Contains(post.AuthorUserId) || sourceIds.Contains(post.ContainerId))
            group save by new { post.AuthorUserId, post.ContainerType, post.ContainerId } into grouped
            select new InteractionAggregate(grouped.Key.AuthorUserId, grouped.Key.ContainerType, grouped.Key.ContainerId, grouped.Count()))
            .ToListAsync(cancellationToken);

    internal Task<List<InteractionAggregate>> LoadShareSignalsAsync(
        Guid viewerUserId,
        DateTimeOffset lookbackStart,
        DateTimeOffset asOfUtc,
        Guid[] creatorIds,
        Guid[] sourceIds,
        CancellationToken cancellationToken) =>
        (
            from share in dbContext.PostShares.AsNoTracking()
            join post in dbContext.Posts.AsNoTracking() on share.OriginalPostId equals post.Id
            where share.SharingUserId == viewerUserId && share.DeletedAtUtc == null &&
                  share.CreatedAtUtc >= lookbackStart && share.CreatedAtUtc <= asOfUtc &&
                  (creatorIds.Contains(post.AuthorUserId) || sourceIds.Contains(post.ContainerId))
            group share by new { post.AuthorUserId, post.ContainerType, post.ContainerId } into grouped
            select new InteractionAggregate(grouped.Key.AuthorUserId, grouped.Key.ContainerType, grouped.Key.ContainerId, grouped.Count()))
            .ToListAsync(cancellationToken);

    internal Task<List<WatchAggregate>> LoadWatchSignalsAsync(
        Guid viewerUserId,
        DateTimeOffset lookbackStart,
        DateTimeOffset asOfUtc,
        Guid[] creatorIds,
        int completionThreshold,
        CancellationToken cancellationToken) =>
        (
            from view in dbContext.ReelViews.AsNoTracking()
            join post in dbContext.Posts.AsNoTracking() on view.ReelPostId equals post.Id
            join attachment in dbContext.PostMedia.AsNoTracking() on post.Id equals attachment.PostId
            join media in dbContext.MediaAssets.AsNoTracking() on attachment.MediaId equals media.Id
            where view.ViewerUserId == viewerUserId && view.ViewedAtUtc >= lookbackStart && view.ViewedAtUtc <= asOfUtc &&
                  creatorIds.Contains(post.AuthorUserId) && media.DurationMs != null
            group new { view, media } by post.AuthorUserId into grouped
            select new WatchAggregate(
                grouped.Key,
                grouped.Count(item => item.view.Completed || item.view.WatchDurationMs * 100 >= item.media.DurationMs!.Value * completionThreshold),
                grouped.Count(item => !item.view.Completed && item.view.WatchDurationMs * 100 <= item.media.DurationMs!.Value * 20)))
            .ToListAsync(cancellationToken);

    internal Task<List<SourceAggregate>> LoadSourceActivityAsync(
        Guid viewerUserId,
        DateTimeOffset lookbackStart,
        DateTimeOffset asOfUtc,
        Guid[] sourceIds,
        CancellationToken cancellationToken) =>
        QuerySourcePosts(viewerUserId, lookbackStart, asOfUtc, sourceIds)
            .GroupBy(post => new { post.ContainerType, post.ContainerId })
            .Select(group => new SourceAggregate(group.Key.ContainerType, group.Key.ContainerId, group.Count()))
            .ToListAsync(cancellationToken);

    internal sealed record InteractionAggregate(Guid AuthorUserId, PostContainerType ContainerType, Guid ContainerId, int Count);

    internal sealed record WatchAggregate(Guid AuthorUserId, int StrongCount, int EarlyExitCount);

    internal sealed record SourceAggregate(PostContainerType ContainerType, Guid ContainerId, int Count);

    internal IQueryable<Post> QueryPostsAt(DateTimeOffset asOfUtc) =>
        dbContext.Posts.AsNoTracking().Where(post => post.CreatedAtUtc <= asOfUtc);

    internal IQueryable<PostShare> QuerySharesAt(DateTimeOffset asOfUtc) =>
        dbContext.PostShares.AsNoTracking()
            .Where(share => share.DeletedAtUtc == null && share.CreatedAtUtc <= asOfUtc);

    internal async Task<List<ShareRow>> LoadShareWindowAsync(
        IQueryable<PostShare> window, int limit, CancellationToken cancellationToken)
    {
        var posts = (await GetDbSetAsync()).AsNoTracking();
        return await (
            from share in window
            join post in posts on share.OriginalPostId equals post.Id
            where post.DeletedAtUtc == null
            orderby share.CreatedAtUtc descending, share.Id descending
            select new ShareRow(share, post))
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    internal Task<List<MediaRow>> LoadReadyMediaAsync(
        Guid[] postIds, CancellationToken cancellationToken) =>
        (
            from attachment in dbContext.PostMedia.AsNoTracking()
            join asset in dbContext.MediaAssets.AsNoTracking() on attachment.MediaId equals asset.Id
            where postIds.Contains(attachment.PostId) && asset.Status == MediaStatus.READY && asset.DeletedAtUtc == null
            orderby attachment.PostId, attachment.SortOrder
            select new MediaRow(attachment.PostId, asset))
            .ToListAsync(cancellationToken);

    internal sealed record ShareRow(PostShare Share, Post Post);
    internal sealed record MediaRow(Guid PostId, MediaAsset Asset);
}
