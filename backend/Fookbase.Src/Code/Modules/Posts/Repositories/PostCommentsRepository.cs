using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Profile.Common;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class PostCommentsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Comment>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal async Task<Comment?> FindActiveCommentAsync(Guid commentId, CancellationToken cancellationToken) =>
        await dbContext.Comments.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == commentId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<Comment?> FindActiveCommentForUpdateAsync(Guid commentId, CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Id == commentId && item.DeletedAtUtc == null,
            includeDetails: false, cancellationToken: cancellationToken);

    internal IQueryable<Comment> QueryActivePostComments(Guid postId) =>
        dbContext.Comments.AsNoTracking()
            .Where(comment => comment.PostId == postId && comment.DeletedAtUtc == null);

    internal async Task<Dictionary<Guid, string>> LoadFallbackCommentAuthorHandlesAsync(
        Guid[] missingAuthorIds,
        CancellationToken cancellationToken) =>
        await dbContext.Users.AsNoTracking()
            .Where(user => missingAuthorIds.Contains(user.Id))
            .ToDictionaryAsync(
                user => user.Id,
                user => PublicProfileHandle.From(user.UserName ?? "Người dùng"),
                cancellationToken);

    internal IQueryable<CommentMention> QueryCommentMentions(Guid[] commentIds) =>
        dbContext.CommentMentions.AsNoTracking()
            .Where(mention => commentIds.Contains(mention.CommentId));

    internal IQueryable<CommentReaction> QueryReactionRows(Guid[] commentIds) =>
        dbContext.CommentReactions.AsNoTracking()
            .Where(reaction => commentIds.Contains(reaction.CommentId));
}
