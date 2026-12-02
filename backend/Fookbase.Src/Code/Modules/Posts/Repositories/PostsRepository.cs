using Fookbase.Api.Modules.Events.Entities;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Users.Common;
using Fookbase.Api.Modules.Users.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class PostsRepository(IDbContextProvider<FookbaseDbContext> dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Post>(dbContextProvider)
{
    internal Task<Post?> FindActivePostForUpdateAsync(Guid postId, CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Id == postId && item.DeletedAtUtc == null,
            includeDetails: false, cancellationToken: cancellationToken);

    internal async Task<int> ClearOtherPinnedPostsAsync(Guid actorUserId, Guid postId, CancellationToken cancellationToken) =>
        await (await GetDbSetAsync())
            .Where(item => item.AuthorUserId == actorUserId &&
                item.ContainerType == PostContainerType.PROFILE &&
                item.DeletedAtUtc == null && item.Id != postId && item.IsPinned)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.IsPinned, false),
                cancellationToken);

    internal async Task<Post?> FindActivePostAsync(Guid postId, CancellationToken cancellationToken) =>
        await (await GetDbSetAsync()).AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == postId && item.DeletedAtUtc == null,
            cancellationToken);

    internal async Task<List<PostMedia>> LoadPostMediaForUpdateAsync(Guid postId, CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).PostMedia.Where(x => x.PostId == postId).ToListAsync(cancellationToken);

    internal async Task<bool> HasPostMediaAsync(Guid postId, Guid mediaId, CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).PostMedia.AnyAsync(
            x => x.PostId == postId && x.MediaId == mediaId, cancellationToken);

    internal async Task<Dictionary<Guid, int>> LoadCommentCountsAsync(Guid[] postIds, CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).Comments.AsNoTracking()
            .Where(comment => postIds.Contains(comment.PostId) && comment.DeletedAtUtc == null)
            .GroupBy(comment => comment.PostId)
            .Select(group => new { PostId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.PostId, item => item.Count, cancellationToken);

    internal async Task<Dictionary<Guid, int>> LoadShareCountsAsync(Guid[] postIds, CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).PostShares.AsNoTracking()
            .Where(share => postIds.Contains(share.OriginalPostId))
            .GroupBy(share => share.OriginalPostId)
            .Select(group => new { PostId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.PostId, item => item.Count, cancellationToken);

    internal async Task<IQueryable<PostReaction>> QueryReactionCountsAsync(Guid[] postIds) =>
        (await GetDbContextAsync()).PostReactions.AsNoTracking()
            .Where(reaction => postIds.Contains(reaction.PostId));

    internal async Task<Dictionary<Guid, string>> LoadViewerReactionsAsync(
        Guid[] postIds,
        Guid viewerUserId,
        CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).PostReactions.AsNoTracking()
            .Where(reaction => postIds.Contains(reaction.PostId) && reaction.UserId == viewerUserId)
            .ToDictionaryAsync(
                reaction => reaction.PostId,
                reaction => reaction.Type.ToString().ToLowerInvariant(),
                cancellationToken);

    internal async Task<HashSet<Guid>> LoadSavedPostIdsAsync(
        Guid[] postIds,
        Guid viewerUserId,
        CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).PostSaves.AsNoTracking()
            .Where(save => postIds.Contains(save.PostId) && save.UserId == viewerUserId)
            .Select(save => save.PostId)
            .ToHashSetAsync(cancellationToken);

    internal async Task<List<PostMedia>> LoadAttachmentsAsync(Guid[] postIds, CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).PostMedia.AsNoTracking()
            .Where(x => postIds.Contains(x.PostId)).OrderBy(x => x.SortOrder)
            .ToListAsync(cancellationToken);

    internal async Task<IQueryable<PostMention>> QueryPostMentionsAsync(Guid[] postIds) =>
        (await GetDbContextAsync()).PostMentions.AsNoTracking()
            .Where(mention => postIds.Contains(mention.PostId));

    internal async Task<Dictionary<Guid, string>> LoadMentionedProfilesAsync(
        Guid[] mentionedUserIds,
        CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).UserProfiles.AsNoTracking()
            .Where(profile => mentionedUserIds.Contains(profile.UserId))
            .Select(profile => new { profile.UserId, profile.User.UserName })
            .ToDictionaryAsync(profile => profile.UserId, profile => PublicProfileHandle.From(profile.UserName), cancellationToken);

    internal async Task<IQueryable<Page>> QueryPagesAsync(Guid[] pageIds) =>
        (await GetDbContextAsync()).Pages.AsNoTracking().Where(page => pageIds.Contains(page.Id) && page.DeletedAtUtc == null);

    internal async Task<IQueryable<UserProfile>> QueryAuthorProfilesAsync(Guid[] userIds) =>
        (await GetDbContextAsync()).UserProfiles.AsNoTracking()
            .Where(profile => userIds.Contains(profile.UserId));

    internal async Task<Dictionary<Guid, string>> LoadFallbackAuthorUsernamesAsync(
        Guid[] missingAuthorUserIds,
        CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).Users.AsNoTracking()
            .Where(user => missingAuthorUserIds.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => user.UserName ?? "Người dùng",
                cancellationToken);

    internal async Task<IQueryable<Post>> QueryPostsAsync() =>
        (await GetDbSetAsync()).AsNoTracking();

    internal async Task<Event?> FindEventAsync(Guid eventId, CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).Events.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == eventId, cancellationToken);

    internal Task<bool> ActivePostExistsAsync(Guid postId, CancellationToken cancellationToken) =>
        this.AnyAsync(post => post.Id == postId && post.DeletedAtUtc == null, cancellationToken: cancellationToken);
}
