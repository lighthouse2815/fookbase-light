using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class ExternalLoginTicketRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, ExternalLoginTicket>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<ExternalLoginTicket?> FindByCodeAsync(
        string codeHash,
        string client,
        ExternalLoginTicketPurpose purpose,
        CancellationToken cancellationToken) =>
        FindAsync(item => item.CodeHash == codeHash && item.Client == client && item.Purpose == purpose,
            includeDetails: false, cancellationToken: cancellationToken);

    internal Task<int> TryConsumeCompletionTicketAsync(
        ExternalLoginTicket completion,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.ExternalLoginTickets
            .Where(item => item.Id == completion.Id && item.ConsumedAtUtc == null && item.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.ConsumedAtUtc, now),
                cancellationToken);
}
