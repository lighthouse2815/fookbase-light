using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Messages.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class ConversationMapper
{
    internal static ConversationResponse ToConversationResponse(
        Conversation conversation,
        Guid actorUserId,
        ConversationParticipant actor,
        Message? lastMessage,
        int unreadCount,
        IReadOnlyList<ConversationParticipant> participants) => MapConversation(
            conversation,
            participantUserId: conversation.Type == ConversationType.DIRECT
                ? participants.SingleOrDefault(participant => participant.UserId != actorUserId)?.UserId
                : null,
            lastMessage: lastMessage is null ? null : MessageMapper.ToMessageResponse(lastMessage, null, [], []),
            unreadCount,
            participants: participants.Select(ConversationParticipantMapper.ToParticipantResponse).ToArray(),
            isMuted: actor.MutedUntilUtc is not null && actor.MutedUntilUtc > DateTimeOffset.UtcNow,
            isArchived: actor.ArchivedAtUtc is not null);

    [MapperIgnoreTarget(nameof(ConversationResponse.ParticipantProfile))]
    private static partial ConversationResponse MapConversation(
        Conversation conversation, Guid? participantUserId, MessageResponse? lastMessage, int unreadCount,
        IReadOnlyList<ConversationParticipantResponse> participants, bool isMuted, bool isArchived);

    private static string MapConversationType(ConversationType value) => value.ToString().ToLowerInvariant();
}
