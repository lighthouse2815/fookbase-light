using Fookbase.Api.Modules.Ads.Domain.Enums;
using Fookbase.Api.Modules.Ads.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Ads.Repositories;

public sealed class AdProposalRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, AdProposal>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<AdProposal?> FindReadOnlyAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.AdProposals.AsNoTracking().SingleOrDefaultAsync(proposal => proposal.Id == id, cancellationToken);

    internal Task<AdProposal?> FindForUpdateAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.AdProposals
            .FromSqlInterpolated($"SELECT * FROM \"AdProposals\" WHERE \"Id\" = {id} FOR NO KEY UPDATE")
            .SingleOrDefaultAsync(cancellationToken);

    internal async Task<(List<AdProposal> Items, int Total)> ListAsync(Guid? userId, AdProposalStatus? status,
        int offset, int limit, CancellationToken cancellationToken)
    {
        var query = dbContext.AdProposals.AsNoTracking();
        if (userId is Guid ownerId) query = query.Where(proposal => proposal.UserId == ownerId);
        if (status is AdProposalStatus filter) query = query.Where(proposal => proposal.Status == filter);

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(proposal => proposal.CreatedAtUtc)
            .ThenByDescending(proposal => proposal.Id)
            .Skip(offset).Take(limit).ToListAsync(cancellationToken);
        return (items, total);
    }
}
