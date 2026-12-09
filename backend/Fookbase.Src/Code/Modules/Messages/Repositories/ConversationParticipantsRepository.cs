using Fookbase.Api.Modules.Messages.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Repositories;

public sealed class ConversationParticipantsRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, ConversationParticipant>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<Guid[]> LoadActiveConversationIdsAsync(Guid viewerUserId, CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking()
            .Where(participant => participant.UserId == viewerUserId && participant.LeftAtUtc == null)
            .Select(participant => participant.ConversationId)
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

    internal Task<List<ConversationParticipant>> LoadRecipientParticipantsAsync(
        Guid conversationId,
        Guid[] recipients,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants
            .Where(participant => participant.ConversationId == conversationId &&
                                  participant.LeftAtUtc == null &&
                                  recipients.Contains(participant.UserId))
            .ToListAsync(cancellationToken);

    internal Task<List<ConversationParticipant>> LoadConversationParticipantsForUpdateAsync(
        Guid conversationId,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.Where(participant => participant.ConversationId == conversationId)
            .ToListAsync(cancellationToken);

    internal Task<ConversationParticipant?> FindActiveParticipantAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.SingleOrDefaultAsync(
            participant => participant.ConversationId == conversationId &&
                           participant.UserId == userId &&
                           participant.LeftAtUtc == null,
            cancellationToken);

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

    internal Task<Guid[]> LoadRecipientsAsync(
        Conversation conversation,
        Guid senderUserId,
        CancellationToken cancellationToken) =>
        dbContext.ConversationParticipants.AsNoTracking()
            .Where(participant => participant.ConversationId == conversation.Id &&
                                  participant.LeftAtUtc == null &&
                                  participant.UserId != senderUserId)
            .Select(participant => participant.UserId)
            .ToArrayAsync(cancellationToken);

    internal void AddConversationParticipants(IEnumerable<ConversationParticipant> items) =>
        dbContext.ConversationParticipants.AddRange(items);

    internal void AddConversationParticipant(ConversationParticipant item) =>
        dbContext.ConversationParticipants.Add(item);
}
