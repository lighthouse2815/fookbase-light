using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class RefreshTokenRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, RefreshToken>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.AsNoTracking()
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

    internal Task<RefreshToken?> FindByHashForUserAsync(string tokenHash, Guid userId, CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.AsNoTracking()
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash && token.UserId == userId, cancellationToken);

    internal void DetachRefreshToken(RefreshToken token) =>
        dbContext.Entry(token).State = EntityState.Detached;
}
