using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;

namespace Fookbase.Api.Modules.Messages.Mappers;

internal static class MessageNotificationMapper
{
    internal static IncomingMessageResponse ToIncomingMessageResponse(
        MessageNotification notification,
        Conversation conversation,
        IReadOnlyList<ConversationParticipant> participants,
        Message message,
        int unreadCount,
        MessageResponse messageResponse)
    {
        var recipient = participants.Single(participant => participant.UserId == notification.RecipientUserId);
        var conversationResponse = ConversationMapper.ToConversationResponse(
            conversation, recipient.UserId, recipient, message, unreadCount, participants);
        return new IncomingMessageResponse(conversationResponse, messageResponse);
    }
}
