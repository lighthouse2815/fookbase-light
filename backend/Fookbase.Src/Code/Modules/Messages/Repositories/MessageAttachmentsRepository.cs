using Fookbase.Api.Modules.Messages.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Repositories;

public sealed class MessageAttachmentsRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, MessageAttachment>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<List<Conversation>> LoadConversationsWithMediaAsync(
        Guid actorUserId,
        Guid mediaId,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken) =>
        (from participant in dbContext.ConversationParticipants.AsNoTracking()
         join conversation in dbContext.Conversations.AsNoTracking() on participant.ConversationId equals conversation.Id
         where participant.UserId == actorUserId && participant.LeftAtUtc == null &&
               (conversation.PhotoMediaId == mediaId ||
                dbContext.MessageAttachments.Any(attachment =>
                    attachment.MediaId == mediaId &&
                    dbContext.Messages.Any(message => message.Id == attachment.MessageId &&
                        message.ConversationId == conversation.Id &&
                        message.DeletedAtUtc == null &&
                        !blockedUserIds.Contains(message.SenderUserId))))
         select conversation).Distinct().ToListAsync(cancellationToken);

    internal Task<List<MessageAttachment>> LoadAttachmentsAsync(Guid[] ids, CancellationToken cancellationToken) =>
        dbContext.MessageAttachments.AsNoTracking().Where(attachment => ids.Contains(attachment.MessageId)).ToListAsync(cancellationToken);

    internal void AddMessageAttachments(IEnumerable<MessageAttachment> items) =>
        dbContext.MessageAttachments.AddRange(items);

    internal Task<int> DeleteMessageAttachmentsAsync(Guid messageId, CancellationToken cancellationToken) =>
        dbContext.MessageAttachments.Where(attachment => attachment.MessageId == messageId).ExecuteDeleteAsync(cancellationToken);
}
