using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Users.Common;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class PostCommentsRepository(IDbContextProvider<FookbaseDbContext> dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Comment>(dbContextProvider)
{
    internal async Task<Comment?> FindActiveCommentAsync(Guid commentId, CancellationToken cancellationToken) =>
        await (await GetDbSetAsync()).AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == commentId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<Comment?> FindActiveCommentForUpdateAsync(Guid commentId, CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Id == commentId && item.DeletedAtUtc == null,
            includeDetails: false, cancellationToken: cancellationToken);

    internal async Task<IQueryable<Comment>> QueryActivePostCommentsAsync(Guid postId) =>
        (await GetDbSetAsync()).AsNoTracking()
            .Where(comment => comment.PostId == postId && comment.DeletedAtUtc == null);

    internal async Task<Dictionary<Guid, string>> LoadFallbackCommentAuthorHandlesAsync(
        Guid[] missingAuthorIds,
        CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).Users.AsNoTracking()
            .Where(user => missingAuthorIds.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => PublicProfileHandle.From(user.UserName ?? "Người dùng"),
                cancellationToken);

    internal async Task<IQueryable<CommentMention>> QueryCommentMentionsAsync(Guid[] commentIds) =>
        (await GetDbContextAsync()).CommentMentions.AsNoTracking()
            .Where(mention => commentIds.Contains(mention.CommentId));

    internal async Task<IQueryable<CommentReaction>> QueryReactionRowsAsync(Guid[] commentIds) =>
        (await GetDbContextAsync()).CommentReactions.AsNoTracking()
            .Where(reaction => commentIds.Contains(reaction.CommentId));
}
