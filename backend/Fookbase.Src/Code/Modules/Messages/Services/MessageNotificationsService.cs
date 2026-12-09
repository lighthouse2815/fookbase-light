using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Mappers;
using Fookbase.Api.Modules.Messages.Repositories;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class MessageNotificationsService(
    MessageNotificationsRepository messageNotificationsRepository,
    ConversationsRepository conversationsRepository,
    MessagesRepository messagesRepository,
    ConversationsService conversationsService,
    MessageResponseLoader messageResponseLoader,
    UserBlockService userBlockService)
{
    public async Task<PagedResponse<IncomingMessageResponse>> GetUnreadNotificationsAsync(Guid actorUserId, MessagePageRequest request, CancellationToken cancellationToken = default)
    {
        var blocked = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var (notifications, total) = await messageNotificationsRepository.LoadUnreadNotificationsPageAsync(
            actorUserId, blocked, request.Offset, request.Limit, cancellationToken);
        var conversationIds = notifications.Select(notification => notification.ConversationId).Distinct().ToArray();
        var messageIds = notifications.Select(notification => notification.MessageId).Distinct().ToArray();
        var conversationMap = await conversationsRepository.LoadConversationsAsync(conversationIds, cancellationToken);
        var messageMap = (await messagesRepository.LoadMessagesByIdAsync(messageIds, cancellationToken)).ToDictionary(message => message.Id);
        var participants = await conversationsService.LoadParticipantMapAsync(conversationIds, cancellationToken);
        var unread = await conversationsService.GetUnreadCountsAsync(actorUserId, conversationIds, blocked, cancellationToken);
        var responses = (await messageResponseLoader.BuildMessageResponsesAsync(messageMap.Values, actorUserId, blocked, cancellationToken)).ToDictionary(message => message.Id);
        var items = notifications
            .Where(notification => conversationMap.ContainsKey(notification.ConversationId) && responses.ContainsKey(notification.MessageId))
            .Select(notification => MessageNotificationMapper.ToIncomingMessageResponse(
                notification,
                conversationMap[notification.ConversationId],
                participants[notification.ConversationId],
                messageMap[notification.MessageId],
                unread.GetValueOrDefault(notification.ConversationId),
                responses[notification.MessageId]))
            .ToArray();
        return new PagedResponse<IncomingMessageResponse>(items, request.Offset, request.Limit, total);
    }
}
