using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Messages.Common;
using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Stories.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Repositories;

public sealed class MessagesRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Message>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<Guid[]> LoadActiveConversationIdsAsync(Guid viewerUserId, CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking()
            .Where(participant => participant.UserId == viewerUserId && participant.LeftAtUtc == null)
            .Select(participant => participant.ConversationId)
            .ToArrayAsync(cancellationToken);

    internal Task<Guid[]> LoadBlockedUserIdsAsync(Guid viewerUserId, CancellationToken cancellationToken) =>
        dbContext.BlockedUsers.AsNoTracking()
            .Where(block => block.BlockerUserId == viewerUserId || block.BlockedUserId == viewerUserId)
            .Select(block => block.BlockerUserId == viewerUserId ? block.BlockedUserId : block.BlockerUserId)
            .ToArrayAsync(cancellationToken);

    internal Task<Guid[]> LoadVisibleOnlineParticipantsAsync(
        Guid[] conversationIds,
        Guid[] onlineUserIds,
        Guid[] blockedUserIds,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking()
            .Where(participant => conversationIds.Contains(participant.ConversationId) &&
                                  participant.LeftAtUtc == null &&
                                  onlineUserIds.Contains(participant.UserId) &&
                                  !blockedUserIds.Contains(participant.UserId))
            .Select(participant => participant.UserId)
            .Distinct()
            .ToArrayAsync(cancellationToken);

    internal Task<Guid[]> LoadPresenceRecipientsAsync(
        Guid[] conversationIds,
        Guid subjectUserId,
        Guid[] blockedUserIds,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking()
            .Where(participant => conversationIds.Contains(participant.ConversationId) &&
                                  participant.LeftAtUtc == null && participant.UserId != subjectUserId &&
                                  !blockedUserIds.Contains(participant.UserId))
            .Select(participant => participant.UserId)
            .Distinct()
            .ToArrayAsync(cancellationToken);

    internal Task<int> CountUsersAsync(Guid[] participantIds, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().CountAsync(user => participantIds.Contains(user.Id), cancellationToken);

    internal IQueryable<Message> QueryVisibleConversationMessages(Guid conversationId, IReadOnlySet<Guid> blockedUserIds) =>
        dbContext.Messages.AsNoTracking().Where(message => message.ConversationId == conversationId && !blockedUserIds.Contains(message.SenderUserId));

    internal Task<Message?> FindLatestVisibleMessageAsync(
        Guid conversationId,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken) =>
        dbContext.Messages.Where(message => message.ConversationId == conversationId && !blockedUserIds.Contains(message.SenderUserId)).OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).FirstOrDefaultAsync(cancellationToken);

    internal Task<int> MarkMessagesReadAsync(
        Guid conversationId,
        Guid actorUserId,
        Message lastRead,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.Messages.Where(message => message.ConversationId == conversationId && message.SenderUserId != actorUserId && message.ReadAtUtc == null &&
                (message.CreatedAtUtc < lastRead.CreatedAtUtc || (message.CreatedAtUtc == lastRead.CreatedAtUtc && message.Id.CompareTo(lastRead.Id) <= 0)))
            .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.ReadAtUtc, now), cancellationToken);

    internal Task<int> MarkMessageNotificationsReadAsync(
        Guid actorUserId,
        Guid conversationId,
        Message lastRead,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.MessageNotifications.Where(notification => notification.RecipientUserId == actorUserId && notification.ConversationId == conversationId && notification.ReadAtUtc == null && notification.CreatedAtUtc <= lastRead.CreatedAtUtc)
            .ExecuteUpdateAsync(setters => setters.SetProperty(notification => notification.ReadAtUtc, now), cancellationToken);

    internal Task<List<ConversationParticipant>> LoadRecipientParticipantsAsync(
        Guid conversationId,
        Guid[] recipients,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.Where(participant => participant.ConversationId == conversationId && participant.LeftAtUtc == null && recipients.Contains(participant.UserId)).ToListAsync(cancellationToken);

    internal Task<Message?> FindMessageForUpdateAsync(Guid messageId, CancellationToken cancellationToken) =>
        FindAsync(item => item.Id == messageId, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<int> DeleteMessageAttachmentsAsync(Guid messageId, CancellationToken cancellationToken) =>
        dbContext.MessageAttachments.Where(attachment => attachment.MessageId == messageId).ExecuteDeleteAsync(cancellationToken);

    internal Task<int> DeleteMessageReactionsAsync(Guid messageId, CancellationToken cancellationToken) =>
        dbContext.MessageReactions.Where(reaction => reaction.MessageId == messageId).ExecuteDeleteAsync(cancellationToken);

    internal Task<Message?> FindMessageAsync(Guid messageId, CancellationToken cancellationToken) =>
        FindAsync(item => item.Id == messageId, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<MessageReaction?> FindReactionForUpdateAsync(
        Guid messageId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        dbContext.MessageReactions.SingleOrDefaultAsync(item => item.MessageId == messageId && item.UserId == actorUserId, cancellationToken);

    internal Task<Message?> FindMessageForRemoveReactionAsync(Guid messageId, CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().SingleOrDefaultAsync(item => item.Id == messageId, cancellationToken);

    internal Task<List<ConversationParticipant>> LoadConversationParticipantsForUpdateAsync(
        Guid conversationId,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.Where(participant => participant.ConversationId == conversationId).ToListAsync(cancellationToken);

    internal Task<Message?> FindLatestMessageAsync(Guid conversationId, CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().Where(message => message.ConversationId == conversationId).OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).FirstOrDefaultAsync(cancellationToken);

    internal Task<ConversationParticipant?> FindParticipantForUpdateAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.SingleOrDefaultAsync(participant => participant.ConversationId == conversationId && participant.UserId == userId && participant.LeftAtUtc == null, cancellationToken);

    internal Task<List<Message>> SearchConversationMessagesAsync(
        Guid conversationId,
        IReadOnlySet<Guid> blocked,
        string query,
        CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().Where(message => message.ConversationId == conversationId && message.DeletedAtUtc == null && message.Content != null && !blocked.Contains(message.SenderUserId) && EF.Functions.ILike(message.Content, $"%{query}%"))
            .OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).Take(50).ToListAsync(cancellationToken);

    internal Task<List<Conversation>> FindMediaConversationIdsAsync(
        Guid actorUserId,
        Guid mediaId,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken) =>
        (from participant in dbContext.ConversationParticipants.AsNoTracking()
         join conversation in dbContext.Conversations.AsNoTracking() on participant.ConversationId equals conversation.Id
         where participant.UserId == actorUserId && participant.LeftAtUtc == null &&
               (conversation.PhotoMediaId == mediaId || dbContext.MessageAttachments.Any(attachment => attachment.MediaId == mediaId && dbContext.Messages.Any(message => message.Id == attachment.MessageId && message.ConversationId == conversation.Id && message.DeletedAtUtc == null && !blockedUserIds.Contains(message.SenderUserId))))
         select conversation).Distinct().ToListAsync(cancellationToken);

    internal IQueryable<MessageNotification> QueryUnreadNotifications(
        Guid actorUserId,
        IReadOnlySet<Guid> blockedUserIds) =>
        from notification in dbContext.MessageNotifications.AsNoTracking()
        join message in dbContext.Messages.AsNoTracking() on notification.MessageId equals message.Id
        join participant in dbContext.ConversationParticipants.AsNoTracking() on new { notification.ConversationId, UserId = actorUserId } equals new { participant.ConversationId, participant.UserId }
        join conversation in dbContext.Conversations.AsNoTracking() on notification.ConversationId equals conversation.Id
        where notification.RecipientUserId == actorUserId && notification.ReadAtUtc == null && participant.LeftAtUtc == null && !blockedUserIds.Contains(message.SenderUserId) && message.DeletedAtUtc == null &&
              (conversation.Type != ConversationType.DIRECT ||
               dbContext.ConversationParticipants.Any(peer => peer.ConversationId == conversation.Id && peer.UserId != actorUserId && peer.LeftAtUtc == null && !blockedUserIds.Contains(peer.UserId)))
        select notification;

    internal Task<Dictionary<Guid, Conversation>> LoadConversationsAsync(
        Guid[] conversationIds,
        CancellationToken cancellationToken) =>
        dbContext.Conversations.AsNoTracking().Where(conversation => conversationIds.Contains(conversation.Id)).ToDictionaryAsync(conversation => conversation.Id, cancellationToken);

    internal Task<List<Message>> LoadMessagesByIdAsync(Guid[] messageIds, CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().Where(message => messageIds.Contains(message.Id)).ToListAsync(cancellationToken);

    internal Task<Conversation?> FindActiveConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
        dbContext.Conversations.SingleOrDefaultAsync(item => item.Id == conversationId, cancellationToken);

    internal Task<ConversationParticipant?> FindActiveParticipantAsync(
        Guid conversationId,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.SingleOrDefaultAsync(item => item.ConversationId == conversationId && item.UserId == actorUserId && item.LeftAtUtc == null, cancellationToken);

    internal Task<Conversation?> FindDirectConversationAsync(
        Guid userId1,
        Guid userId2,
        CancellationToken cancellationToken) =>
        dbContext.Conversations.SingleOrDefaultAsync(conversation => conversation.Type == ConversationType.DIRECT && conversation.User1Id == userId1 && conversation.User2Id == userId2, cancellationToken);

    internal Task<Guid?> FindOtherUserIdAsync(
        Conversation conversation,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking()
            .Where(participant => participant.ConversationId == conversation.Id && participant.UserId != actorUserId && participant.LeftAtUtc == null)
            .Select(participant => (Guid?)participant.UserId)
            .SingleOrDefaultAsync(cancellationToken);

    internal Task<ConversationParticipant> LoadActorAsync(
        Conversation conversation,
        Guid actorUserId,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking().SingleAsync(item => item.ConversationId == conversation.Id && item.UserId == actorUserId, cancellationToken);

    internal Task<List<ConversationParticipant>> LoadParticipantsAsync(
        Conversation conversation,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking().Where(item => item.ConversationId == conversation.Id && item.LeftAtUtc == null).ToListAsync(cancellationToken);

    internal Task<List<ConversationParticipant>> LoadConversationParticipantsAsync(
        IReadOnlyCollection<Guid> conversationIds,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking().Where(item => conversationIds.Contains(item.ConversationId) && item.LeftAtUtc == null).ToListAsync(cancellationToken);

    internal Task<List<Message>> LoadLatestMessagesAsync(
        IReadOnlyCollection<Guid> conversationIds,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().Where(message => conversationIds.Contains(message.ConversationId) && !blockedUserIds.Contains(message.SenderUserId))
            .GroupBy(message => message.ConversationId).Select(group => group.OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).First()).ToListAsync(cancellationToken);

    internal Task<Dictionary<Guid, int>> LoadUnreadCountsAsync(
        Guid actorUserId,
        IReadOnlyCollection<Guid> conversationIds,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken) =>
        (from message in dbContext.Messages.AsNoTracking()
         join participant in dbContext.ConversationParticipants.AsNoTracking() on message.ConversationId equals participant.ConversationId
         where participant.UserId == actorUserId && participant.LeftAtUtc == null && conversationIds.Contains(message.ConversationId) && message.SenderUserId != actorUserId && message.DeletedAtUtc == null && !blockedUserIds.Contains(message.SenderUserId) &&
               (participant.LastReadMessageCreatedAtUtc == null || participant.LastReadMessageId == null || message.CreatedAtUtc > participant.LastReadMessageCreatedAtUtc ||
                (message.CreatedAtUtc == participant.LastReadMessageCreatedAtUtc && message.Id.CompareTo(participant.LastReadMessageId.Value) > 0))
         group message by message.ConversationId into groupByConversation
         select new { ConversationId = groupByConversation.Key, Count = groupByConversation.Count() }).ToDictionaryAsync(item => item.ConversationId, item => item.Count, cancellationToken);

    internal Task<List<MessageAttachment>> LoadAttachmentsAsync(Guid[] ids, CancellationToken cancellationToken) =>
        dbContext.MessageAttachments.AsNoTracking().Where(attachment => ids.Contains(attachment.MessageId)).ToListAsync(cancellationToken);

    internal Task<List<MessageReaction>> LoadReactionsAsync(
        Guid[] ids,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken) =>
        dbContext.MessageReactions.AsNoTracking().Where(reaction => ids.Contains(reaction.MessageId) && !blockedUserIds.Contains(reaction.UserId)).ToListAsync(cancellationToken);

    internal Task<Dictionary<Guid, Message>> LoadRepliesAsync(
        Guid[] replyIds,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().Where(message => replyIds.Contains(message.Id) && !blockedUserIds.Contains(message.SenderUserId)).ToDictionaryAsync(message => message.Id, cancellationToken);

    internal Task<Dictionary<Guid, Story>> LoadStoriesAsync(
        Guid[] storyIds,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.Stories.AsNoTracking()
            .Where(story => storyIds.Contains(story.Id) && story.DeletedAtUtc == null &&
                            story.ExpiresAtUtc > now)
            .ToDictionaryAsync(story => story.Id, cancellationToken);

    internal Task<Dictionary<Guid, string>> LoadMediaTypesAsync(Guid[] mediaIds, CancellationToken cancellationToken) =>
        MediaRepository.ReadyAssets(dbContext.MediaAssets.AsNoTracking())
            .Where(asset => mediaIds.Contains(asset.Id))
            .Select(asset => new { asset.Id, asset.MediaType })
            .ToDictionaryAsync(
                item => item.Id,
                item => item.MediaType.ToString().ToLowerInvariant(),
                cancellationToken);

    internal Task<Guid[]> LoadRecipientsAsync(
        Conversation conversation,
        Guid senderUserId,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking().Where(participant => participant.ConversationId == conversation.Id && participant.LeftAtUtc == null && participant.UserId != senderUserId).Select(participant => participant.UserId).ToArrayAsync(cancellationToken);

    internal void AddConversation(Conversation item) =>
        dbContext.Conversations.Add(item);

    internal void DetachAddedConversation(Conversation conversation)
    {
        foreach (var participant in conversation.Participants.ToArray())
            dbContext.Entry(participant).State = EntityState.Detached;

        dbContext.Entry(conversation).State = EntityState.Detached;
    }

    internal void AddConversationParticipants(IEnumerable<ConversationParticipant> items) =>
        dbContext.ConversationParticipants.AddRange(items);

    internal void AddConversationParticipant(ConversationParticipant item) =>
        dbContext.ConversationParticipants.Add(item);

    internal void AddMessageAttachments(IEnumerable<MessageAttachment> items) =>
        dbContext.MessageAttachments.AddRange(items);

    internal void AddMessageNotification(MessageNotification item) =>
        dbContext.MessageNotifications.Add(item);

    internal Task<List<ConversationRow>> LoadConversationsForUserAsync(
        Guid actorUserId, IReadOnlySet<Guid> blockedUserIds, bool includeArchived, string? searchTerm, ConversationCursor? cursor,
        int limit, CancellationToken cancellationToken)
    {
        var query = from participant in dbContext.ConversationParticipants.AsNoTracking()
                    join conversation in dbContext.Conversations.AsNoTracking() on participant.ConversationId equals conversation.Id
                    where participant.UserId == actorUserId && participant.LeftAtUtc == null &&
                          (includeArchived || participant.ArchivedAtUtc == null) &&
                          (conversation.Type != ConversationType.DIRECT ||
                           dbContext.ConversationParticipants.Any(peer => peer.ConversationId == conversation.Id && peer.UserId != actorUserId && peer.LeftAtUtc == null && !blockedUserIds.Contains(peer.UserId)))
                    select new { Conversation = conversation, Participant = participant };

        if (!string.IsNullOrEmpty(searchTerm))
        {
            var matchingUserIds = dbContext.UserProfiles.AsNoTracking()
                .Where(profile => profile.DisplayName.ToLower().Contains(searchTerm))
                .Select(profile => (Guid?)profile.UserId);

            query = query.Where(item =>
                (item.Conversation.Type == ConversationType.GROUP && item.Conversation.Title != null &&
                 item.Conversation.Title.ToLower().Contains(searchTerm)) ||
                (item.Conversation.Type == ConversationType.DIRECT && matchingUserIds.Contains(
                    item.Conversation.User1Id == actorUserId ? item.Conversation.User2Id : item.Conversation.User1Id)));
        }

        if (cursor is not null)
            query = query.Where(item => item.Conversation.LastMessageAtUtc < cursor.LastMessageAtUtc ||
                (item.Conversation.LastMessageAtUtc == cursor.LastMessageAtUtc && item.Conversation.Id.CompareTo(cursor.ConversationId) < 0));
        return query.OrderByDescending(item => item.Conversation.LastMessageAtUtc).ThenByDescending(item => item.Conversation.Id).Take(limit + 1)
            .Select(item => new ConversationRow(item.Conversation, item.Participant))
            .ToListAsync(cancellationToken);
    }

    internal sealed record ConversationRow(Conversation Conversation, ConversationParticipant Participant);

    internal Task<Message?> FindVisibleMessageForUpdateAsync(
        Guid conversationId, Guid messageId, IReadOnlySet<Guid> blockedUserIds, CancellationToken cancellationToken) =>
        FindAsync(message => message.ConversationId == conversationId &&
            message.Id == messageId && !blockedUserIds.Contains(message.SenderUserId), includeDetails: false, cancellationToken: cancellationToken);

    internal Task<Message?> FindConversationMessageAsync(Guid conversationId, Guid messageId, CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().SingleOrDefaultAsync(
            message => message.Id == messageId && message.ConversationId == conversationId, cancellationToken);
}
