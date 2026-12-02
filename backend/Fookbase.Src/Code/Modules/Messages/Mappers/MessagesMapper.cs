using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Messages.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class MessagesMapper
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
            lastMessage: lastMessage is null ? null : ToMessageResponse(lastMessage, null, [], []),
            unreadCount,
            participants: participants.Select(MapParticipant).ToArray(),
            isMuted: actor.MutedUntilUtc is not null && actor.MutedUntilUtc > DateTimeOffset.UtcNow,
            isArchived: actor.ArchivedAtUtc is not null);

    private static partial ConversationResponse MapConversation(
        Conversation conversation, Guid? participantUserId, MessageResponse? lastMessage, int unreadCount,
        IReadOnlyList<ConversationParticipantResponse> participants, bool isMuted, bool isArchived);

    internal static MessageResponse ToMessageResponse(
        Message message,
        Message? replyTo,
        IEnumerable<MessageAttachment> attachments,
        IEnumerable<MessageReaction> reactions,
        MessageStoryReferenceResponse? story = null) => MapMessage(
            message,
            content: VisibleContent(message),
            replyTo: replyTo is null ? null : MapReplyPreview(replyTo, VisibleContent(replyTo), replyTo.DeletedAtUtc is not null),
            attachments: message.DeletedAtUtc is null
                ? attachments.OrderBy(attachment => attachment.SortOrder).Select(MapAttachment).ToArray()
                : [],
            reactions: message.DeletedAtUtc is null ? reactions.Select(ToReactionResponse).ToArray() : [],
            story: message.DeletedAtUtc is null
                ? story ?? (message.StoryId is null
                    ? null
                    : new MessageStoryReferenceResponse(message.StoryId.Value, false, null, null))
                : null);

    private static partial MessageResponse MapMessage(
        Message message, string? content, MessageReplyPreviewResponse? replyTo,
        IReadOnlyList<MessageAttachmentResponse> attachments, IReadOnlyList<MessageReactionResponse> reactions,
        MessageStoryReferenceResponse? story);

    private static partial MessageReplyPreviewResponse MapReplyPreview(Message message, string? content, bool isDeleted);

    private static partial MessageAttachmentResponse MapAttachment(MessageAttachment attachment);

    internal static partial MessageReactionResponse ToReactionResponse(MessageReaction reaction);

    private static partial ConversationParticipantResponse MapParticipant(ConversationParticipant participant);

    private static string? VisibleContent(Message message) => message.DeletedAtUtc is null ? message.Content : null;

    private static string MapConversationType(ConversationType value) => value.ToString().ToLowerInvariant();

    private static string MapMessageType(MessageType value) => value.ToString().ToLowerInvariant();

    private static string MapReactionType(MessageReactionType value) => value.ToString().ToLowerInvariant();

    private static string MapParticipantRole(ConversationParticipantRole value) => value.ToString().ToLowerInvariant();
}
