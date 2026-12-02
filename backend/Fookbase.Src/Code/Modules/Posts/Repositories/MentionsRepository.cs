using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Posts.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class MentionsRepository(IDbContextProvider<FookbaseDbContext> dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, PostMention>(dbContextProvider)
{
    internal async Task<List<PostMention>> LoadPostMentionsForUpdateAsync(Guid sourceId, CancellationToken cancellationToken) =>
        await (await GetDbSetAsync())
            .Where(mention => mention.PostId == sourceId)
            .ToListAsync(cancellationToken);

    internal async Task<List<CommentMention>> LoadCommentMentionsForUpdateAsync(
        Guid sourceId,
        CancellationToken cancellationToken) =>
        await (await GetDbContextAsync()).CommentMentions
            .Where(mention => mention.CommentId == sourceId)
            .ToListAsync(cancellationToken);

    internal async Task<IQueryable<User>> QueryMentionedProfilesAsync(string[] requestedUsernames) =>
        (await GetDbContextAsync()).Users.AsNoTracking()
            .Where(user => user.Profile != null &&
                user.UserName != null && requestedUsernames.Contains(user.UserName.ToLower()));

    internal async Task RemoveCommentMentionsAsync(IEnumerable<CommentMention> items) =>
        (await GetDbContextAsync()).CommentMentions.RemoveRange(items);

    internal async Task AddCommentMentionsAsync(IEnumerable<CommentMention> items) =>
        (await GetDbContextAsync()).CommentMentions.AddRange(items);
}
