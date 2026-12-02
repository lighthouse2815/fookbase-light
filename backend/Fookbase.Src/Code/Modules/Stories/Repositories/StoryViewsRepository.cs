using Fookbase.Api.Modules.Stories.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Stories.Repositories;

public sealed class StoryViewsRepository(IDbContextProvider<FookbaseDbContext> dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, StoryView>(dbContextProvider)
{
    internal Task<StoryView?> FindForUpdateAsync(
        Guid storyId,
        Guid viewerUserId,
        CancellationToken cancellationToken) =>
        FindAsync(
            view => view.StoryId == storyId && view.ViewerUserId == viewerUserId,
            includeDetails: false,
            cancellationToken: cancellationToken);

    internal async Task<IQueryable<StoryView>> QueryStoryViewsAsync(Guid storyId) =>
        (await GetDbSetAsync()).AsNoTracking()
            .Where(view => view.StoryId == storyId);

    internal async Task<HashSet<Guid>> LoadViewedStoryIdsAsync(
        Guid viewerUserId,
        Guid[] storyIds,
        CancellationToken cancellationToken) =>
        await (await GetDbSetAsync()).AsNoTracking()
            .Where(view => view.ViewerUserId == viewerUserId && storyIds.Contains(view.StoryId))
            .Select(view => view.StoryId)
            .ToHashSetAsync(cancellationToken);

    internal async Task<Dictionary<Guid, int>> LoadViewerCountsAsync(
        Guid[] storyIds,
        CancellationToken cancellationToken) =>
        await (await GetDbSetAsync()).AsNoTracking()
            .Where(view => storyIds.Contains(view.StoryId))
            .GroupBy(view => view.StoryId)
            .Select(group => new { StoryId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.StoryId, row => row.Count, cancellationToken);
}
