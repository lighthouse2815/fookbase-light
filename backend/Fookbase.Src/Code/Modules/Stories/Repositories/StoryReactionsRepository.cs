using Fookbase.Api.Modules.Stories.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Stories.Repositories;

public sealed class StoryReactionsRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, StoryReaction>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<StoryReaction?> FindForUpdateAsync(
        Guid storyId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        FindAsync(
            reaction => reaction.StoryId == storyId && reaction.UserId == actorUserId,
            includeDetails: false,
            cancellationToken: cancellationToken);

    internal async Task<Dictionary<Guid, StoryReaction>> LoadReactionsAsync(
        Guid storyId,
        Guid[] viewerIds,
        CancellationToken cancellationToken) =>
        await dbContext.StoryReactions.AsNoTracking()
            .Where(reaction => reaction.StoryId == storyId && viewerIds.Contains(reaction.UserId))
            .ToDictionaryAsync(reaction => reaction.UserId, cancellationToken);

    internal async Task<Dictionary<Guid, int>> LoadReactionCountsAsync(Guid[] storyIds, CancellationToken cancellationToken) =>
        await dbContext.StoryReactions.AsNoTracking()
            .Where(reaction => storyIds.Contains(reaction.StoryId))
            .GroupBy(reaction => reaction.StoryId)
            .Select(group => new { StoryId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.StoryId, row => row.Count, cancellationToken);

    internal async Task<Dictionary<Guid, StoryReaction>> LoadViewerReactionsAsync(
        Guid[] storyIds,
        Guid viewerUserId,
        CancellationToken cancellationToken) =>
        await dbContext.StoryReactions.AsNoTracking()
            .Where(reaction => storyIds.Contains(reaction.StoryId) && reaction.UserId == viewerUserId)
            .ToDictionaryAsync(reaction => reaction.StoryId, cancellationToken);
}
