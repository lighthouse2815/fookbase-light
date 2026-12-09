using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Repositories;

public sealed class MessageNotificationsRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, MessageNotification>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal async Task<(List<MessageNotification> Items, int Total)> LoadUnreadNotificationsPageAsync(
        Guid actorUserId, IReadOnlySet<Guid> blockedUserIds, int offset, int limit, CancellationToken cancellationToken)
    {
        var query =
            from notification in dbContext.MessageNotifications.AsNoTracking()
            join message in dbContext.Messages.AsNoTracking() on notification.MessageId equals message.Id
            join participant in dbContext.ConversationParticipants.AsNoTracking()
                on new { notification.ConversationId, UserId = actorUserId }
                equals new { participant.ConversationId, participant.UserId }
            join conversation in dbContext.Conversations.AsNoTracking() on notification.ConversationId equals conversation.Id
            where notification.RecipientUserId == actorUserId &&
                  notification.ReadAtUtc == null &&
                  participant.LeftAtUtc == null &&
                  !blockedUserIds.Contains(message.SenderUserId) &&
                  message.DeletedAtUtc == null &&
                  (conversation.Type != ConversationType.DIRECT ||
                   dbContext.ConversationParticipants.Any(peer => peer.ConversationId == conversation.Id &&
                       peer.UserId != actorUserId && peer.LeftAtUtc == null && !blockedUserIds.Contains(peer.UserId)))
            select notification;

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(notification => notification.CreatedAtUtc)
            .Skip(offset).Take(limit).ToListAsync(cancellationToken);
        return (items, total);
    }

    internal void AddMessageNotification(MessageNotification item) =>
        dbContext.MessageNotifications.Add(item);

    internal Task<int> MarkMessageNotificationsReadAsync(
        Guid actorUserId,
        Guid conversationId,
        DateTimeOffset lastReadMessageCreatedAtUtc,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.MessageNotifications
            .Where(notification => notification.RecipientUserId == actorUserId &&
                                   notification.ConversationId == conversationId &&
                                   notification.ReadAtUtc == null &&
                                   notification.CreatedAtUtc <= lastReadMessageCreatedAtUtc)
            .ExecuteUpdateAsync(setters => setters.SetProperty(notification => notification.ReadAtUtc, now), cancellationToken);
}
