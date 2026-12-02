using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Posts.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class MentionsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, PostMention>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal async Task<List<PostMention>> LoadPostMentionsForUpdateAsync(Guid sourceId, CancellationToken cancellationToken) =>
        await dbContext.PostMentions
            .Where(mention => mention.PostId == sourceId)
            .ToListAsync(cancellationToken);

    internal async Task<List<CommentMention>> LoadCommentMentionsForUpdateAsync(
        Guid sourceId,
        CancellationToken cancellationToken) =>
        await dbContext.CommentMentions
            .Where(mention => mention.CommentId == sourceId)
            .ToListAsync(cancellationToken);

    internal IQueryable<User> QueryMentionedProfiles(string[] requestedUsernames) =>
        dbContext.Users.AsNoTracking()
            .Where(user => user.Profile != null &&
                user.UserName != null && requestedUsernames.Contains(user.UserName.ToLower()));

    internal void RemoveCommentMentions(IEnumerable<CommentMention> items) =>
        dbContext.CommentMentions.RemoveRange(items);

    internal void AddCommentMentions(IEnumerable<CommentMention> items) =>
        dbContext.CommentMentions.AddRange(items);
}
