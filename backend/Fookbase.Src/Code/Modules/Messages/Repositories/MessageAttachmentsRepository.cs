using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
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

    internal async Task<ILookup<Guid, MessageAttachmentResponse>> LoadAttachmentsAsync(
        Guid[] messageIds, CancellationToken cancellationToken)
    {
        var readyMedia = MediaRepository.ReadyAssets(dbContext.MediaAssets.AsNoTracking());
        var rows = await (from attachment in dbContext.MessageAttachments.AsNoTracking()
                          join media in readyMedia on attachment.MediaId equals media.Id
                          where messageIds.Contains(attachment.MessageId)
                          select new { attachment.MessageId, attachment.SortOrder, media.Url, media.MediaType })
            .ToListAsync(cancellationToken);

        return rows.ToLookup(row => row.MessageId, row => new MessageAttachmentResponse(
            row.Url, row.SortOrder, row.MediaType == MediaType.VIDEO ? "video" : "image"));
    }

    internal Task<int> DeleteMessageAttachmentsAsync(Guid messageId, CancellationToken cancellationToken) =>
        dbContext.MessageAttachments.Where(attachment => attachment.MessageId == messageId).ExecuteDeleteAsync(cancellationToken);
}
