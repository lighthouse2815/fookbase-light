using Fookbase.Api.Modules.Ads.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Ads.Repositories;

public sealed class AdBannerRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, AdBanner>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<AdBanner?> FindSidebarAsync(CancellationToken cancellationToken) =>
        dbContext.AdBanners.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

    internal Task<AdBanner?> FindSidebarForUpdateAsync(CancellationToken cancellationToken) =>
        dbContext.AdBanners.SingleOrDefaultAsync(cancellationToken);

    internal Task<bool> UserExistsAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.Users.AnyAsync(user => user.Id == userId, cancellationToken);

    internal Task LockSidebarAsync(CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlRawAsync(
            "SELECT pg_advisory_xact_lock(hashtextextended('ads:sidebar', 0))", cancellationToken);
}
