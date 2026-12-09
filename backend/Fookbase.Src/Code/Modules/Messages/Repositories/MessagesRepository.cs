using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Stories.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Repositories;

public sealed class MessagesRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Message>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal async Task<(List<Message> Items, int Total)> LoadConversationMessagesPageAsync(
        Guid conversationId,
        IReadOnlySet<Guid> blockedUserIds,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Messages.AsNoTracking()
            .Where(message => message.ConversationId == conversationId && !blockedUserIds.Contains(message.SenderUserId));

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(message => message.CreatedAtUtc)
            .ThenByDescending(message => message.Id)
            .Skip(offset).Take(limit)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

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

    internal Task<Message?> FindMessageAsync(Guid messageId, CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().SingleOrDefaultAsync(item => item.Id == messageId, cancellationToken);

    internal Task<Message?> FindLatestMessageAsync(Guid conversationId, CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().Where(message => message.ConversationId == conversationId).OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).FirstOrDefaultAsync(cancellationToken);

    internal Task<List<Message>> SearchConversationMessagesAsync(
        Guid conversationId,
        IReadOnlySet<Guid> blocked,
        string query,
        CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().Where(message => message.ConversationId == conversationId && message.DeletedAtUtc == null && message.Content != null && !blocked.Contains(message.SenderUserId) && EF.Functions.ILike(message.Content, $"%{query}%"))
            .OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).Take(50).ToListAsync(cancellationToken);

    internal Task<List<Message>> LoadMessagesByIdAsync(Guid[] messageIds, CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().Where(message => messageIds.Contains(message.Id)).ToListAsync(cancellationToken);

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

    internal Task<Message?> FindVisibleMessageForUpdateAsync(
        Guid conversationId, Guid messageId, IReadOnlySet<Guid> blockedUserIds, CancellationToken cancellationToken) =>
        FindAsync(message => message.ConversationId == conversationId &&
            message.Id == messageId && !blockedUserIds.Contains(message.SenderUserId), includeDetails: false, cancellationToken: cancellationToken);

    internal Task<Message?> FindConversationMessageAsync(Guid conversationId, Guid messageId, CancellationToken cancellationToken) =>
        dbContext.Messages.AsNoTracking().SingleOrDefaultAsync(
            message => message.Id == messageId && message.ConversationId == conversationId, cancellationToken);
}
