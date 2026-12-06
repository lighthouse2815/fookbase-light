using Fookbase.Api.Modules.Ads.DTOs.Responses;
using Fookbase.Api.Shared.Caching;
using Microsoft.Extensions.Caching.Hybrid;

namespace Fookbase.Api.Modules.Ads.Repositories;

internal sealed class AdBannerReadCache(
    [FromKeyedServices(CacheVersions.ReadCacheServiceKey)] HybridCache hybridCache,
    CacheVersions cacheVersions,
    IServiceScopeFactory serviceScopeFactory)
{
    private static readonly HybridCacheEntryOptions CacheOptions = new()
    {
        Expiration = TimeSpan.FromMinutes(1),
        LocalCacheExpiration = TimeSpan.FromSeconds(20)
    };

    internal async Task<AdBannerSettingsResponse?> LoadAsync(CancellationToken cancellationToken)
    {
        var version = cacheVersions.Get(CacheRegion.AdSettings);
        var entry = await hybridCache.GetOrCreateAsync($"ads-sidebar:{version}", serviceScopeFactory, static async (scopeFactory, token) =>
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<FookbaseDbContext>();
            return new CachedSidebar(await AdBannerRepository.QuerySidebarSettingsAsync(dbContext, token));
        }, CacheOptions, cancellationToken: cancellationToken);

        return entry.Settings;
    }

    private sealed record CachedSidebar(AdBannerSettingsResponse? Settings);
}
