using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Repositories;

public sealed class ConversationsRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, Conversation>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal async Task<(List<ConversationRow> Items, int Total)> LoadConversationsForUserAsync(
        Guid actorUserId, IReadOnlySet<Guid> blockedUserIds, bool includeArchived, string? searchTerm, int offset,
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

        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(item => item.Conversation.LastMessageAtUtc)
            .ThenByDescending(item => item.Conversation.Id)
            .Skip(offset).Take(limit)
            .Select(item => new ConversationRow(item.Conversation, item.Participant))
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    internal Task<Dictionary<Guid, Conversation>> LoadConversationsAsync(
        Guid[] conversationIds,
        CancellationToken cancellationToken) =>
        dbContext.Conversations.AsNoTracking().Where(conversation => conversationIds.Contains(conversation.Id)).ToDictionaryAsync(conversation => conversation.Id, cancellationToken);

    internal Task<Conversation?> FindActiveConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
        dbContext.Conversations.SingleOrDefaultAsync(item => item.Id == conversationId, cancellationToken);

    internal Task<Conversation?> FindDirectConversationAsync(
        Guid userId1,
        Guid userId2,
        CancellationToken cancellationToken) =>
        dbContext.Conversations.SingleOrDefaultAsync(conversation => conversation.Type == ConversationType.DIRECT && conversation.User1Id == userId1 && conversation.User2Id == userId2, cancellationToken);

    internal void AddConversation(Conversation item) =>
        dbContext.Conversations.Add(item);

    internal void DetachAddedConversation(Conversation conversation)
    {
        foreach (var participant in conversation.Participants.ToArray())
            dbContext.Entry(participant).State = EntityState.Detached;

        dbContext.Entry(conversation).State = EntityState.Detached;
    }

    internal sealed record ConversationRow(Conversation Conversation, ConversationParticipant Participant);
}
