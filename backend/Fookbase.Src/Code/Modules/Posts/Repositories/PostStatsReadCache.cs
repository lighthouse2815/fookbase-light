using System.Security.Cryptography;
using System.Text;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Shared.Caching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace Fookbase.Api.Modules.Posts.Repositories;

internal sealed class PostStatsReadCache(
    [FromKeyedServices(CacheVersions.ReadCacheServiceKey)] HybridCache cache,
    CacheVersions versions,
    IServiceScopeFactory scopes)
{
    private static readonly HybridCacheEntryOptions CacheOptions = new()
    {
        Expiration = TimeSpan.FromSeconds(15),
        LocalCacheExpiration = TimeSpan.FromSeconds(5)
    };

    internal ValueTask<Dictionary<Guid, PostStatsSnapshot>> GetAsync(Guid[] postIds, CancellationToken cancellationToken)
    {
        var ids = postIds.Distinct().Order().ToArray();
        var batch = Convert.ToHexString(SHA256.HashData(Encoding.ASCII.GetBytes(string.Join(',', ids))));
        var version = versions.Get(CacheRegion.PostStatistics);
        return cache.GetOrCreateAsync($"post-stats:{version}:{batch}", (Scopes: scopes, Ids: ids), static async (state, token) =>
        {
            // Coalesced reads can outlive the request that opened the cache miss.
            await using var scope = state.Scopes.CreateAsyncScope();
            return await QueryAsync(scope.ServiceProvider.GetRequiredService<FookbaseDbContext>(), state.Ids, token);
        }, CacheOptions, cancellationToken: cancellationToken);
    }

    internal static Task<Dictionary<Guid, PostStatsSnapshot>> QueryAsync(
        FookbaseDbContext dbContext, Guid[] postIds, CancellationToken cancellationToken) =>
        dbContext.PostStats.AsNoTracking()
            .Where(stats => postIds.Contains(stats.PostId))
            .Select(stats => new PostStatsSnapshot(stats.PostId, stats.CommentCount, stats.ShareCount,
                stats.ReactionsByType, stats.ViewCount, stats.CompletionCount))
            .ToDictionaryAsync(stats => stats.PostId, cancellationToken);
}

internal sealed record PostStatsSnapshot(
    Guid PostId, int CommentCount, int ShareCount, int[] ReactionsByType, long ViewCount, long CompletionCount)
{
    internal Dictionary<string, int> GetReactionCounts()
    {
        var counts = new Dictionary<string, int>();
        foreach (var type in Enum.GetValues<ReactionType>())
        {
            if ((int)type < ReactionsByType.Length && ReactionsByType[(int)type] > 0)
                counts.Add(type.ToString().ToLowerInvariant(), ReactionsByType[(int)type]);
        }
        return counts;
    }
}
