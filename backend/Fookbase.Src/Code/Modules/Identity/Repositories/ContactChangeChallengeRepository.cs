using Fookbase.Api.Modules.Identity.Entities;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class ContactChangeChallengeRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, ContactChangeChallenge>(fookbaseDbContextProvider)
{
    internal Task<ContactChangeChallenge?> FindByUserIdAsync(Guid userId, CancellationToken cancellationToken) =>
        FindAsync(challenge => challenge.UserId == userId, includeDetails: false, cancellationToken: cancellationToken);
}
