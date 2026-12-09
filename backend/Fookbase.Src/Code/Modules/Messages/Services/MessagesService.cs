using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Messages.Hubs;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Modules.Mobile.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.SignalR;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class MessagesService(
    MessagesRepository messagesRepository,
    ConversationParticipantsRepository conversationParticipantsRepository,
    MessageAttachmentsRepository messageAttachmentsRepository,
    MessageReactionsRepository messageReactionsRepository,
    MessageNotificationsRepository messageNotificationsRepository,
    MessageResponseLoader messageResponseLoader,
    ConversationsService conversationsService,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    IHubContext<MessagesHub> messagesHubContext,
    UserBlockService userBlockService,
    MediaService mediaService,
    PushNotificationService pushNotificationService)
{
    public async Task<PagedResponse<MessageResponse>> GetMessagesAsync(
        Guid actorUserId,
        Guid conversationId,
        MessagePageRequest request,
        CancellationToken cancellationToken = default)
    {
        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(
            actorUserId,
            conversationId,
            cancellationToken);

        await conversationsService.EnsureConversationRelationshipAsync(
            conversation,
            actorUserId,
            cancellationToken);

        var blockedUserIds = (await userBlockService.GetAccessSnapshotAsync(
            actorUserId,
            cancellationToken)).BlockedUserIds;

        var (page, total) = await messagesRepository.LoadConversationMessagesPageAsync(
            conversationId,
            blockedUserIds,
            request.Offset,
            request.Limit,
            cancellationToken);

        var items = (await messageResponseLoader.BuildMessageResponsesAsync(
            page,
            actorUserId,
            blockedUserIds,
            cancellationToken)).Reverse().ToArray();

        return new PagedResponse<MessageResponse>(
            items,
            request.Offset,
            request.Limit,
            total);
    }

    public Task<MessageResponse> SendMessageAsync(
        Guid actorUserId,
        Guid conversationId,
        SendMessageRequest request,
        CancellationToken cancellationToken = default) =>
        SendMessageCoreAsync(
            actorUserId,
            conversationId,
            request,
            null,
            cancellationToken);

    public async Task<MessageResponse> SendStoryReplyAsync(
        Guid actorUserId,
        Guid storyAuthorUserId,
        Guid storyId,
        string? content,
        CancellationToken cancellationToken = default)
    {
        var conversation = await conversationsService.GetOrCreateDirectConversationAsync(
            actorUserId, storyAuthorUserId, cancellationToken);

        return await SendMessageCoreAsync(
            actorUserId,
            conversation.Id,
            new SendMessageRequest(content),
            storyId,
            cancellationToken);
    }

    private async Task<MessageResponse> SendMessageCoreAsync(
        Guid actorUserId,
        Guid conversationId,
        SendMessageRequest request,
        Guid? storyId,
        CancellationToken cancellationToken)
    {
        var attachmentIds = request.MediaIds?.ToArray() ?? [];

        var content = request.Content?.Trim();

        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(
            actorUserId,
            conversationId,
            cancellationToken);

        await conversationsService.EnsureConversationRelationshipAsync(
            conversation,
            actorUserId,
            cancellationToken);

        if (request.ReplyToMessageId is not null)
        {
            var replyTo = await messagesRepository.FindConversationMessageAsync(
                conversationId,
                request.ReplyToMessageId.Value,
                cancellationToken);

            if (replyTo is null)
            {
                throw new BusinessException(ErrorCode.INVALID_MESSAGE_REPLY);
            }

            await conversationsService.EnsureMessageVisibleAsync(
                actorUserId,
                replyTo,
                cancellationToken);
        }

        if (attachmentIds.Length > 0)
        {
            await mediaService.ValidatePostMediaAsync(
                actorUserId,
                attachmentIds,
                cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;

        var message = new Message(
            Guid.NewGuid(),
            conversationId,
            actorUserId,
            attachmentIds.Length == 0 ? MessageType.TEXT : MessageType.MEDIA,
            string.IsNullOrWhiteSpace(content) ? null : content,
            request.ReplyToMessageId,
            now,
            storyId);

        conversation.RecordMessage(now);

        await messagesRepository.InsertAsync(
            message,
            cancellationToken: cancellationToken);

        messageAttachmentsRepository.AddMessageAttachments(
            attachmentIds.Select((mediaId, index) => new MessageAttachment(message.Id, mediaId, index)));

        var recipients = await conversationsService.GetVisibleRecipientUserIdsAsync(
            conversation,
            actorUserId,
            cancellationToken);

        var recipientParticipants = await conversationParticipantsRepository.LoadRecipientParticipantsAsync(
            conversationId,
            recipients,
            cancellationToken);

        foreach (var recipient in recipientParticipants)
        {
            recipient.MarkDelivered(message.Id);
            messageNotificationsRepository.AddMessageNotification(
                new MessageNotification(
                    Guid.NewGuid(),
                    recipient.UserId,
                    conversationId,
                    message.Id,
                    now));
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        var actorBlockedUserIds = (await userBlockService.GetAccessSnapshotAsync(
            actorUserId,
            cancellationToken)).BlockedUserIds;

        var response = (await messageResponseLoader.BuildMessageResponsesAsync(
            [message],
            actorUserId,
            actorBlockedUserIds,
            cancellationToken))[0];

        foreach (var recipient in recipients)
        {
            var recipientBlockedUserIds = (await userBlockService.GetAccessSnapshotAsync(
                recipient,
                cancellationToken)).BlockedUserIds;

            var recipientResponse = (await messageResponseLoader.BuildMessageResponsesAsync(
                [message],
                recipient,
                recipientBlockedUserIds,
                cancellationToken))[0];

            var sidebar = await conversationsService.BuildConversationResponseAsync(
                conversation,
                recipient,
                cancellationToken);

            await messagesHubContext.Clients.User(
                recipient.ToString()).SendAsync(
                    "MessageReceived",
                    new IncomingMessageResponse(sidebar, recipientResponse),
                    cancellationToken);

            await messagesHubContext.Clients.User(
                recipient.ToString()).SendAsync(
                    "MessageCreated",
                    recipientResponse,
                    cancellationToken);
        }

        await pushNotificationService.SendMessageAsync(
            recipients,
            conversationId,
            cancellationToken);

        return response;
    }

    public async Task<MessageResponse> EditMessageAsync(
        Guid actorUserId,
        Guid messageId,
        EditMessageRequest request,
         CancellationToken cancellationToken = default)
    {
        var content = request.Content.Trim();

        var message = await messagesRepository.FindAsync(
            item => item.Id == messageId,
            includeDetails: false,
            cancellationToken: cancellationToken);

        if (message is null)
        {
            throw new BusinessException(ErrorCode.MESSAGE_NOT_FOUND);
        }

        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(
            actorUserId,
            message.ConversationId,
            cancellationToken);

        if (message.SenderUserId != actorUserId)
        {
            throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        }

        message.Edit(content, DateTimeOffset.UtcNow);

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        var actorBlockedUserIds = (await userBlockService.GetAccessSnapshotAsync(
            actorUserId,
            cancellationToken)).BlockedUserIds;

        var response = (await messageResponseLoader.BuildMessageResponsesAsync(
            [message],
            actorUserId,
            actorBlockedUserIds,
            cancellationToken))[0];

        await NotifyMessageChangedAsync(
            conversation,
            actorUserId,
            "MessageEdited",
            message,
            cancellationToken);

        return response;
    }

    public async Task DeleteMessageAsync(
        Guid actorUserId,
        Guid messageId,
        CancellationToken cancellationToken = default)
    {
        var message = await messagesRepository.FindAsync(
            item => item.Id == messageId,
            includeDetails: false,
            cancellationToken: cancellationToken);

        if (message is null)
        {
            throw new BusinessException(ErrorCode.MESSAGE_NOT_FOUND);
        }

        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(
            actorUserId,
            message.ConversationId,
            cancellationToken);

        if (message.SenderUserId != actorUserId)
        {
            throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        }

        message.Delete(DateTimeOffset.UtcNow);

        await messageAttachmentsRepository.DeleteMessageAttachmentsAsync(
            messageId,
            cancellationToken);

        await messageReactionsRepository.DeleteMessageReactionsAsync(
            messageId,
            cancellationToken);

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        await conversationsService.NotifyActiveParticipantsAsync(
            conversation,
            actorUserId,
            "MessageDeleted",
            new {
                MessageId = message.Id,
                ConversationId = message.ConversationId,
                DeletedAtUtc = message.DeletedAtUtc
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<MessageResponse>> SearchMessagesAsync(
        Guid actorUserId,
        Guid conversationId,
        MessageSearchRequest request,
        CancellationToken cancellationToken = default)
    {
        var queryText = request.Query;

        var query = queryText.Trim();

        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(
            actorUserId,
            conversationId,
            cancellationToken);

        await conversationsService.EnsureConversationRelationshipAsync(
            conversation,
            actorUserId,
            cancellationToken);

        var blocked = (await userBlockService.GetAccessSnapshotAsync(
            actorUserId,
            cancellationToken)).BlockedUserIds;

        var messages = await messagesRepository.SearchConversationMessagesAsync(
            conversationId,
            blocked,
            query,
            cancellationToken);

        return await messageResponseLoader.BuildMessageResponsesAsync(
            messages,
            actorUserId,
            blocked,
            cancellationToken);
    }

    public async Task NotifyTypingAsync(
        Guid actorUserId,
        Guid conversationId,
        CancellationToken cancellationToken = default)
    {
        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(
            actorUserId,
            conversationId,
            cancellationToken);

        if (await conversationsService.GetConversationRelationshipErrorAsync(
            conversation,
            actorUserId,
            cancellationToken) is not null) return;

        var typing = new MessageTypingResponse(
            conversationId,
            actorUserId);

        await conversationsService.NotifyActiveParticipantsAsync(
            conversation,
            actorUserId,
            "TypingChanged",
            new { typing.ConversationId, typing.SenderUserId, IsTyping = true },
            cancellationToken);

        await conversationsService.NotifyActiveParticipantsAsync(
            conversation,
            actorUserId,
            "TypingStarted",
            typing,
            cancellationToken);
    }

    private async Task NotifyMessageChangedAsync(
        Conversation conversation,
        Guid actorUserId,
        string eventName,
        Message message,
        CancellationToken cancellationToken)
    {
        var recipients = await conversationsService.GetVisibleRecipientUserIdsForMessageAsync(
            conversation,
            actorUserId,
            message.SenderUserId,
            cancellationToken);

        foreach (var recipient in recipients)
        {
            var blockedUserIds = (await userBlockService.GetAccessSnapshotAsync(
                recipient,
                cancellationToken)).BlockedUserIds;

            var response = (await messageResponseLoader.BuildMessageResponsesAsync(
                [message],
                recipient,
                blockedUserIds,
                cancellationToken))[0];

            await messagesHubContext.Clients.User(
                recipient.ToString()).SendAsync(
                    eventName,
                    response,
                    cancellationToken);
        }
    }
}
