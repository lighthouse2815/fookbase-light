using Fookbase.Api.Modules.Messages.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Repositories;

public sealed class MessageReactionsRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, MessageReaction>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<MessageReaction?> FindReactionForUpdateAsync(
        Guid messageId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        dbContext.MessageReactions.SingleOrDefaultAsync(item => item.MessageId == messageId && item.UserId == actorUserId, cancellationToken);

    internal Task<List<MessageReaction>> LoadReactionsAsync(
        Guid[] ids,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken) =>
        dbContext.MessageReactions.AsNoTracking().Where(reaction => ids.Contains(reaction.MessageId) && !blockedUserIds.Contains(reaction.UserId)).ToListAsync(cancellationToken);

    internal Task<int> DeleteMessageReactionsAsync(Guid messageId, CancellationToken cancellationToken) =>
        dbContext.MessageReactions.Where(reaction => reaction.MessageId == messageId).ExecuteDeleteAsync(cancellationToken);
}
