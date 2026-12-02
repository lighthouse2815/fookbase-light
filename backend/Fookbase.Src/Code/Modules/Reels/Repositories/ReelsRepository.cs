using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Reels.Entities;
using Fookbase.Api.Modules.Users.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using PublicProfileHandle = Fookbase.Api.Modules.Users.Common.PublicProfileHandle;

namespace Fookbase.Api.Modules.Reels.Repositories;

public sealed class ReelsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Post>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal IQueryable<Guid> QueryFollowingUserIds(Guid viewerUserId) =>
        dbContext.UserFollows.AsNoTracking()
            .Where(follow => follow.FollowerUserId == viewerUserId)
            .Select(follow => follow.FollowingUserId);

    internal IQueryable<Guid> QueryFollowedAuthorIds(Guid viewerUserId) =>
        dbContext.UserFollows.AsNoTracking()
            .Where(follow => follow.FollowerUserId == viewerUserId)
            .Select(follow => follow.FollowingUserId);

    internal IQueryable<Guid> QueryReactedReelIds(Guid viewerUserId) =>
        dbContext.PostReactions.AsNoTracking()
            .Where(reaction => reaction.UserId == viewerUserId)
            .Select(reaction => reaction.PostId);

    internal IQueryable<Guid> QueryCommentedReelIds(Guid viewerUserId) =>
        dbContext.Comments.AsNoTracking()
            .Where(comment => comment.AuthorUserId == viewerUserId && comment.DeletedAtUtc == null)
            .Select(comment => comment.PostId);

    internal IQueryable<Guid> QueryCompletedReelIds(Guid viewerUserId) =>
        dbContext.ReelViews.AsNoTracking()
            .Where(view => view.ViewerUserId == viewerUserId && view.Completed)
            .Select(view => view.ReelPostId);

    internal IQueryable<Guid> QueryViewedReelIds(Guid viewerUserId) =>
        dbContext.ReelViews.AsNoTracking()
            .Where(view => view.ViewerUserId == viewerUserId)
            .Select(view => view.ReelPostId);

    internal Task<Post?> FindActiveReelAsync(Guid reelId, CancellationToken cancellationToken) =>
        dbContext.Posts.AsNoTracking().SingleOrDefaultAsync(
            post => post.Id == reelId && post.PostType == PostType.REEL &&
                    post.ContainerType == PostContainerType.PROFILE && post.DeletedAtUtc == null,
            cancellationToken);

    internal IQueryable<UserProfile> QueryProfiles(Guid[] authorIds) =>
        dbContext.UserProfiles.AsNoTracking()
            .Where(profile => authorIds.Contains(profile.UserId));

    internal IQueryable<User> QueryUsers(Guid[] authorIds) =>
        dbContext.Users.AsNoTracking()
            .Where(user => authorIds.Contains(user.Id));

    internal Task<Dictionary<Guid, int>> LoadCommentCountsAsync(Guid[] reelIds, CancellationToken cancellationToken) =>
        dbContext.Comments.AsNoTracking()
            .Where(comment => reelIds.Contains(comment.PostId) && comment.DeletedAtUtc == null)
            .GroupBy(comment => comment.PostId)
            .Select(group => new CountRow(group.Key, group.Count()))
            .ToDictionaryAsync(row => row.Id, row => row.Count, cancellationToken);

    internal IQueryable<PostReaction> QueryReactions(Guid[] reelIds) =>
        dbContext.PostReactions.AsNoTracking()
            .Where(reaction => reelIds.Contains(reaction.PostId));

    internal Task<Dictionary<Guid, string>> LoadViewerReactionsAsync(
        Guid[] reelIds,
        Guid viewerUserId,
        CancellationToken cancellationToken) =>
        dbContext.PostReactions.AsNoTracking()
            .Where(reaction => reelIds.Contains(reaction.PostId) && reaction.UserId == viewerUserId)
            .ToDictionaryAsync(
                reaction => reaction.PostId,
                reaction => reaction.Type.ToString().ToLowerInvariant(),
                cancellationToken);

    internal Task<List<Guid>> LoadSavedReelIdsAsync(Guid viewerUserId, Guid[] reelIds, CancellationToken cancellationToken) =>
        dbContext.PostSaves.AsNoTracking()
            .Where(save => save.UserId == viewerUserId && reelIds.Contains(save.PostId))
            .Select(save => save.PostId)
            .ToListAsync(cancellationToken);

    internal Task<List<Guid>> LoadFollowedAuthorIdsAsync(
        Guid viewerUserId,
        Guid[] authorIds,
        CancellationToken cancellationToken) =>
        dbContext.UserFollows.AsNoTracking()
            .Where(follow => follow.FollowerUserId == viewerUserId && authorIds.Contains(follow.FollowingUserId))
            .Select(follow => follow.FollowingUserId)
            .ToListAsync(cancellationToken);

    internal IQueryable<PostMention> QueryMentionRows(Guid[] reelIds) =>
        dbContext.PostMentions.AsNoTracking()
            .Where(mention => reelIds.Contains(mention.PostId));

    internal Task<Dictionary<Guid, string>> LoadMentionedProfilesAsync(
        Guid[] mentionedUserIds,
        CancellationToken cancellationToken) =>
        dbContext.UserProfiles.AsNoTracking()
            .Where(profile => mentionedUserIds.Contains(profile.UserId))
            .Select(profile => new { profile.UserId, profile.User.UserName })
            .ToDictionaryAsync(profile => profile.UserId, profile => PublicProfileHandle.From(profile.UserName), cancellationToken);

    internal IQueryable<IGrouping<Guid, ReelView>> QueryViewCounts(Guid[] reelIds) =>
        dbContext.ReelViews.AsNoTracking()
            .Where(view => reelIds.Contains(view.ReelPostId))
            .GroupBy(view => view.ReelPostId);

    internal Task<Guid?> LoadReadyVideoMediaIdAsync(Guid reelId, CancellationToken cancellationToken) =>
        dbContext.PostMedia.AsNoTracking()
            .Where(postMedia => postMedia.PostId == reelId)
            .Join(
                QueryReadyVideos(),
                postMedia => postMedia.MediaId,
                asset => asset.Id,
                (postMedia, _) => (Guid?)postMedia.MediaId)
            .SingleOrDefaultAsync(cancellationToken);

    internal Task<MediaAsset?> FindReadyVideoAssetAsync(Guid reelId, CancellationToken cancellationToken) =>
        dbContext.PostMedia.AsNoTracking()
            .Where(postMedia => postMedia.PostId == reelId)
            .Join(
                QueryReadyVideos(),
                postMedia => postMedia.MediaId,
                asset => asset.Id,
                (_, asset) => asset)
            .SingleOrDefaultAsync(cancellationToken);

    internal IQueryable<Post> QueryPosts() =>
        dbContext.Posts.AsNoTracking();

    internal void AddReelView(ReelView item) =>
        dbContext.ReelViews.Add(item);

    private sealed record CountRow(Guid Id, int Count);

    private IQueryable<MediaAsset> QueryReadyVideos() =>
        ReadyVideos(dbContext.MediaAssets.AsNoTracking());

    internal IQueryable<Post> QueryPostsWithReadyVideo() => ApplyReadyMedia(dbContext.Posts);

    private static IQueryable<MediaAsset> ReadyVideos(IQueryable<MediaAsset> assets) =>
        assets.Where(asset =>
            asset.MediaType == MediaType.VIDEO && asset.Status == MediaStatus.READY &&
            asset.DeletedAtUtc == null && asset.ProcessedObjectKey != null &&
            asset.PosterObjectKey != null && asset.DurationMs != null &&
            asset.Width != null && asset.Height != null);

    internal IQueryable<Post> ApplyReadyMedia(IQueryable<Post> posts)
    {
        var readyVideos = ReadyVideos(dbContext.MediaAssets);
        return posts.Where(post => dbContext.PostMedia.Any(postMedia =>
            postMedia.PostId == post.Id && readyVideos.Any(asset => asset.Id == postMedia.MediaId)));
    }

    internal Task<Dictionary<Guid, ReelMediaRow>> LoadReadyMediaAsync(
        Guid[] reelIds, CancellationToken cancellationToken) =>
        (
            from postMedia in dbContext.PostMedia.AsNoTracking()
            join asset in QueryReadyVideos()
                on postMedia.MediaId equals asset.Id
            where reelIds.Contains(postMedia.PostId)
            select new ReelMediaRow(
                postMedia.PostId,
                asset.Id,
                asset.DurationMs ?? 0,
                asset.Width ?? 0,
                asset.Height ?? 0))
            .ToDictionaryAsync(row => row.PostId, cancellationToken);

    internal sealed record ReelMediaRow(Guid PostId, Guid MediaId, long DurationMs, int Width, int Height);
}
