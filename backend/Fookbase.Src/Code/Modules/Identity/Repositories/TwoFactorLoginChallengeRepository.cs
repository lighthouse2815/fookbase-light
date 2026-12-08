using Fookbase.Api.Modules.Identity.Entities;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class TwoFactorLoginChallengeRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, TwoFactorLoginChallenge>(fookbaseDbContextProvider)
{
    internal Task<TwoFactorLoginChallenge?> FindByIdAsync(Guid challengeId, CancellationToken cancellationToken) =>
        FindAsync(challenge => challenge.Id == challengeId, includeDetails: false, cancellationToken: cancellationToken);
}
