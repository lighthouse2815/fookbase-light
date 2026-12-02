using Fookbase.Api.Modules.Posts.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Repositories;

public sealed class SavedPostsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, PostSave>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<bool> IsPostSavedAsync(Guid actorUserId, Guid postId, CancellationToken cancellationToken) =>
        this.AnyAsync(
            save => save.UserId == actorUserId && save.PostId == postId,
            cancellationToken: cancellationToken);

    internal Task<PostSave?> FindPostSaveForUpdateAsync(Guid actorUserId, Guid postId, CancellationToken cancellationToken) =>
        FindAsync(
            item => item.UserId == actorUserId && item.PostId == postId,
            includeDetails: false, cancellationToken: cancellationToken);

    internal IQueryable<PostSave> QuerySavedPosts(Guid userId) =>
        dbContext.PostSaves.AsNoTracking()
            .Where(save => save.UserId == userId && save.Post.DeletedAtUtc == null)
            .Include(save => save.Post);
}
