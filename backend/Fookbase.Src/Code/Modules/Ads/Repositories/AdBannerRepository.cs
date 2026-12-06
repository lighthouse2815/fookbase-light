using Fookbase.Api.Modules.Ads.DTOs.Responses;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Ads.Mappers;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Ads.Repositories;

public sealed class AdBannerRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, AdBanner>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<AdBannerSettingsResponse?> FindSidebarSettingsAsync(CancellationToken cancellationToken) =>
        dbContext.Database.CurrentTransaction is null && ServiceProvider.GetService<AdBannerReadCache>() is { } cache
            ? cache.LoadAsync(cancellationToken)
            : QuerySidebarSettingsAsync(dbContext, cancellationToken);

    internal static async Task<AdBannerSettingsResponse?> QuerySidebarSettingsAsync(
        FookbaseDbContext context, CancellationToken cancellationToken)
    {
        var banner = await context.AdBanners.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return banner is null ? null : AdsMapper.ToSettingsResponse(banner);
    }

    internal Task<AdBanner?> FindSidebarForUpdateAsync(CancellationToken cancellationToken) =>
        dbContext.AdBanners.SingleOrDefaultAsync(cancellationToken);

    internal Task<bool> UserExistsAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.Users.AnyAsync(user => user.Id == userId, cancellationToken);

    internal Task LockSidebarAsync(CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(hashtextextended('ads:sidebar', 0))", cancellationToken);
}
