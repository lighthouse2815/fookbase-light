using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Memories.Repositories;

public sealed class MemoriesRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Post>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal async Task<List<Post>> LoadPostsAsync(
        Guid ownerUserId, DateOnly today, int limit, CancellationToken cancellationToken) =>
        await dbContext.Posts.AsNoTracking()
            .Where(post => post.AuthorUserId == ownerUserId && post.ContainerType == PostContainerType.PROFILE &&
                post.PostType == PostType.STANDARD && post.DeletedAtUtc == null && post.CreatedAtUtc.Year < today.Year &&
                post.CreatedAtUtc.Month == today.Month && post.CreatedAtUtc.Day == today.Day)
            .OrderByDescending(post => post.CreatedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);
}
