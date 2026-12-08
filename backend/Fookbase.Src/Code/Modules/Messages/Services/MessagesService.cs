using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Messages.Common;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Messages.Hubs;
using Fookbase.Api.Modules.Messages.Mappers;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Modules.Mobile.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class MessagesService(
    MessagesRepository messagesRepository,
    ConversationsService conversationsService,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    IHubContext<MessagesHub> messagesHubContext,
    UserBlockService userBlockService,
    MediaService mediaService,
    MediaReadService mediaReadService,
    PushNotificationService pushNotificationService)
{
    public const int MaximumLimit = 100;
    public const int MaximumContentLength = 5_000;

    public async Task<MessageHistoryResponse> GetMessagesAsync(Guid actorUserId, Guid conversationId, MessageHistoryRequest request, CancellationToken cancellationToken = default)
    {
        var before = request.Before;
        var limit = request.Limit;

        var cursor = string.IsNullOrWhiteSpace(before) ? null : MessageCursorCodec.Decode<MessageCursor>(before);
        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        await conversationsService.EnsureConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        var blockedUserIds = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var query = messagesRepository.QueryVisibleConversationMessages(conversationId, blockedUserIds);
        if (cursor is not null)
            query = query.Where(message => message.CreatedAtUtc < cursor.CreatedAtUtc ||
                (message.CreatedAtUtc == cursor.CreatedAtUtc && message.Id.CompareTo(cursor.MessageId) < 0));
        var candidates = await query.OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).Take(limit + 1).ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToArray();
        var items = (await BuildMessageResponsesAsync(page, actorUserId, blockedUserIds, cancellationToken)).Reverse().ToArray();
        return new MessageHistoryResponse(items,
            candidates.Count > limit && page.Length > 0 ? EncodeMessageCursor(page[^1]) : null, candidates.Count > limit);
    }

    public async Task MarkConversationReadAsync(Guid actorUserId, Guid conversationId, MarkConversationReadRequest request, CancellationToken cancellationToken = default)
    {
        var (conversation, participant) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        await conversationsService.EnsureConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        var blockedUserIds = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var lastRead = request.LastReadMessageId is null
            ? await messagesRepository.FindLatestVisibleMessageAsync(conversationId, blockedUserIds, cancellationToken)
            : await messagesRepository.FindVisibleMessageForUpdateAsync(conversationId, request.LastReadMessageId.Value, blockedUserIds, cancellationToken);
        if (lastRead is null)
        {
            throw new BusinessException(ErrorCode.MESSAGE_NOT_FOUND with { Message = "Không tìm thấy tin nhắn trong cuộc trò chuyện này." });
        }
        var now = DateTimeOffset.UtcNow;
        if (!participant.AdvanceReadCursor(lastRead.Id, lastRead.CreatedAtUtc, now)) return;
        if (conversation.Type == ConversationType.DIRECT)
        {
            await messagesRepository.MarkMessagesReadAsync(conversationId, actorUserId, lastRead, now, cancellationToken);
        }
        await messagesRepository.MarkMessageNotificationsReadAsync(actorUserId, conversationId, lastRead, now, cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        var response = new MessagesReadResponse(conversationId, actorUserId, lastRead.Id, now);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "ReadCursorAdvanced", response, cancellationToken);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "MessagesRead", response, cancellationToken);
    }

    public Task<MessageResponse> SendMessageAsync(
        Guid actorUserId,
        Guid conversationId,
        SendMessageRequest request,
        CancellationToken cancellationToken = default) =>
        SendMessageCoreAsync(actorUserId, conversationId, request, null, cancellationToken);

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
        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        await conversationsService.EnsureConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        if (request.ReplyToMessageId is not null)
        {
            var replyTo = await messagesRepository.FindConversationMessageAsync(conversationId, request.ReplyToMessageId.Value, cancellationToken);
            if (replyTo is null)
            {
                throw new BusinessException(ErrorCode.INVALID_MESSAGE_REPLY);
            }
            await conversationsService.EnsureMessageVisibleAsync(actorUserId, replyTo, cancellationToken);
        }
        if (attachmentIds.Length > 0)
        {
            await mediaService.ValidatePostMediaAsync(actorUserId, attachmentIds, cancellationToken);
        }
        var now = DateTimeOffset.UtcNow;
        var message = new Message(Guid.NewGuid(), conversationId, actorUserId, attachmentIds.Length == 0 ? MessageType.TEXT : MessageType.MEDIA,
            string.IsNullOrWhiteSpace(content) ? null : content, request.ReplyToMessageId, now, storyId);
        conversation.RecordMessage(now);
        await messagesRepository.InsertAsync(message, cancellationToken: cancellationToken);
        messagesRepository.AddMessageAttachments(attachmentIds.Select((mediaId, index) => new MessageAttachment(message.Id, mediaId, index)));
        var recipients = await conversationsService.GetVisibleRecipientUserIdsAsync(conversation, actorUserId, cancellationToken);
        var recipientParticipants = await messagesRepository.LoadRecipientParticipantsAsync(conversationId, recipients, cancellationToken);
        foreach (var recipient in recipientParticipants)
        {
            recipient.MarkDelivered(message.Id);
            messagesRepository.AddMessageNotification(new MessageNotification(Guid.NewGuid(), recipient.UserId, conversationId, message.Id, now));
        }
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        var actorBlockedUserIds = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var response = (await BuildMessageResponsesAsync([message], actorUserId, actorBlockedUserIds, cancellationToken))[0];
        foreach (var recipient in recipients)
        {
            var recipientBlockedUserIds = (await userBlockService.GetAccessSnapshotAsync(recipient, cancellationToken)).BlockedUserIds;
            var recipientResponse = (await BuildMessageResponsesAsync([message], recipient, recipientBlockedUserIds, cancellationToken))[0];
            var sidebar = await conversationsService.BuildConversationResponseAsync(conversation, recipient, cancellationToken);
            await messagesHubContext.Clients.User(recipient.ToString()).SendAsync("MessageReceived", new IncomingMessageResponse(sidebar, recipientResponse), cancellationToken);
            await messagesHubContext.Clients.User(recipient.ToString()).SendAsync("MessageCreated", recipientResponse, cancellationToken);
        }
        await pushNotificationService.SendMessageAsync(recipients, conversationId, cancellationToken);
        return response;
    }

    public async Task<MessageResponse> EditMessageAsync(Guid actorUserId, Guid messageId, EditMessageRequest request, CancellationToken cancellationToken = default)
    {
        var content = request.Content.Trim();
        var message = await messagesRepository.FindMessageForUpdateAsync(messageId, cancellationToken);
        if (message is null) throw new BusinessException(ErrorCode.MESSAGE_NOT_FOUND);
        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, message.ConversationId, cancellationToken);
        if (message.SenderUserId != actorUserId) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        try
        {
            message.Edit(content, DateTimeOffset.UtcNow);
        }
        catch (InvalidOperationException)
        {
            throw new BusinessException(ErrorCode.MESSAGE_CANNOT_BE_EDITED);
        }
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        var actorBlockedUserIds = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var response = (await BuildMessageResponsesAsync([message], actorUserId, actorBlockedUserIds, cancellationToken))[0];
        await NotifyMessageChangedAsync(conversation, actorUserId, "MessageEdited", message, cancellationToken);
        return response;
    }

    public async Task DeleteMessageAsync(Guid actorUserId, Guid messageId, CancellationToken cancellationToken = default)
    {
        var message = await messagesRepository.FindMessageForUpdateAsync(messageId, cancellationToken);
        if (message is null) throw new BusinessException(ErrorCode.MESSAGE_NOT_FOUND);
        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, message.ConversationId, cancellationToken);
        if (message.SenderUserId != actorUserId) throw new BusinessException(ErrorCode.CONVERSATION_ACCESS_DENIED);
        message.Delete(DateTimeOffset.UtcNow);
        await messagesRepository.DeleteMessageAttachmentsAsync(messageId, cancellationToken);
        await messagesRepository.DeleteMessageReactionsAsync(messageId, cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "MessageDeleted", new { MessageId = message.Id, ConversationId = message.ConversationId, DeletedAtUtc = message.DeletedAtUtc }, cancellationToken);
    }

    public async Task<IReadOnlyList<MessageResponse>> SearchMessagesAsync(Guid actorUserId, Guid conversationId, MessageSearchRequest request, CancellationToken cancellationToken = default)
    {
        var queryText = request.Query;

        var query = queryText.Trim();
        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        await conversationsService.EnsureConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        var blocked = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var messages = await messagesRepository.SearchConversationMessagesAsync(conversationId, blocked, query, cancellationToken);
        return await BuildMessageResponsesAsync(messages, actorUserId, blocked, cancellationToken);
    }

    public async Task<MediaReadUrlResponse> CreateMessageMediaReadUrlAsync(Guid actorUserId, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var blockedUserIds = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var candidates = await messagesRepository.FindMediaConversationIdsAsync(actorUserId, mediaId, blockedUserIds, cancellationToken);
        foreach (var conversation in candidates)
        {
            if (await conversationsService.GetConversationRelationshipErrorAsync(conversation, actorUserId, cancellationToken) is null)
            {
                return await mediaReadService.FindReadUrlAsync(mediaId, cancellationToken)
                    ?? throw new BusinessException(ErrorCode.MESSAGE_MEDIA_NOT_FOUND);
            }
        }

        throw new BusinessException(ErrorCode.MESSAGE_MEDIA_ACCESS_DENIED);
    }

    public async Task<PagedResponse<IncomingMessageResponse>> GetUnreadNotificationsAsync(Guid actorUserId, MessageNotificationPageRequest request, CancellationToken cancellationToken = default)
    {
        var offset = request.Offset;
        var limit = request.Limit;

        var blocked = (await userBlockService.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var query = messagesRepository.QueryUnreadNotifications(actorUserId, blocked);
        var total = await query.CountAsync(cancellationToken);
        var notifications = await query.OrderByDescending(notification => notification.CreatedAtUtc).Skip(offset).Take(limit).ToListAsync(cancellationToken);
        var conversationIds = notifications.Select(notification => notification.ConversationId).Distinct().ToArray();
        var messageIds = notifications.Select(notification => notification.MessageId).Distinct().ToArray();
        var conversationMap = await messagesRepository.LoadConversationsAsync(conversationIds, cancellationToken);
        var messageMap = (await messagesRepository.LoadMessagesByIdAsync(messageIds, cancellationToken)).ToDictionary(message => message.Id);
        var participants = await conversationsService.LoadParticipantMapAsync(conversationIds, cancellationToken);
        var unread = await conversationsService.GetUnreadCountsAsync(actorUserId, conversationIds, blocked, cancellationToken);
        var responses = (await BuildMessageResponsesAsync(messageMap.Values, actorUserId, blocked, cancellationToken)).ToDictionary(message => message.Id);
        var items = notifications
            .Where(notification => conversationMap.ContainsKey(notification.ConversationId) && responses.ContainsKey(notification.MessageId))
            .Select(notification => new IncomingMessageResponse(
                MessagesMapper.ToConversationResponse(
                    conversationMap[notification.ConversationId],
                    actorUserId,
                    participants[notification.ConversationId].Single(participant => participant.UserId == actorUserId),
                    messageMap[notification.MessageId],
                    unread.GetValueOrDefault(notification.ConversationId),
                    participants[notification.ConversationId]),
                responses[notification.MessageId]))
            .ToArray();
        return new PagedResponse<IncomingMessageResponse>(items, offset, limit, total);
    }

    public async Task NotifyTypingAsync(Guid actorUserId, Guid conversationId, CancellationToken cancellationToken = default)
    {
        var (conversation, _) = await conversationsService.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (await conversationsService.GetConversationRelationshipErrorAsync(conversation, actorUserId, cancellationToken) is not null) return;
        var typing = new MessageTypingResponse(conversationId, actorUserId);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "TypingChanged", new { typing.ConversationId, typing.SenderUserId, IsTyping = true }, cancellationToken);
        await conversationsService.NotifyActiveParticipantsAsync(conversation, actorUserId, "TypingStarted", typing, cancellationToken);
    }

    private async Task<IReadOnlyList<MessageResponse>> BuildMessageResponsesAsync(
        IEnumerable<Message> source,
        Guid viewerUserId,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken)
    {
        var messages = source.ToArray();
        if (messages.Length == 0) return [];
        var ids = messages.Select(message => message.Id).ToArray();
        var replyIds = messages.Where(message => message.ReplyToMessageId is not null).Select(message => message.ReplyToMessageId!.Value).Distinct().ToArray();
        var attachments = await messagesRepository.LoadAttachmentsAsync(ids, cancellationToken);
        var reactions = await messagesRepository.LoadReactionsAsync(ids, blockedUserIds, cancellationToken);
        var replies = replyIds.Length == 0 ? [] : await messagesRepository.LoadRepliesAsync(replyIds, blockedUserIds, cancellationToken);
        var stories = await LoadStoryReferencesAsync(messages, viewerUserId, blockedUserIds, cancellationToken);
        return messages.Select(message => MessagesMapper.ToMessageResponse(
            message,
            replies.GetValueOrDefault(message.ReplyToMessageId ?? Guid.Empty),
            attachments.Where(attachment => attachment.MessageId == message.Id),
            reactions.Where(reaction => reaction.MessageId == message.Id),
            stories.GetValueOrDefault(message.Id))).ToArray();
    }

    private async Task<Dictionary<Guid, MessageStoryReferenceResponse>> LoadStoryReferencesAsync(
        IReadOnlyCollection<Message> messages,
        Guid viewerUserId,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken)
    {
        var references = messages
            .Where(message => message.DeletedAtUtc is null && message.StoryId is not null)
            .Select(message => new { message.Id, StoryId = message.StoryId!.Value })
            .ToArray();
        if (references.Length == 0)
        {
            return [];
        }

        var storyIds = references.Select(reference => reference.StoryId).Distinct().ToArray();
        var now = DateTimeOffset.UtcNow;
        var stories = await messagesRepository.LoadStoriesAsync(storyIds, now, cancellationToken);
        var snapshot = await userBlockService.GetAccessSnapshotAsync(viewerUserId, cancellationToken);
        var mediaIds = stories.Values.Select(story => story.MediaId).Distinct().ToArray();
        var mediaTypes = mediaIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await messagesRepository.LoadMediaTypesAsync(mediaIds, cancellationToken);
        var result = new Dictionary<Guid, MessageStoryReferenceResponse>();
        foreach (var reference in references)
        {
            if (!stories.TryGetValue(reference.StoryId, out var story) || story is null ||
                !mediaTypes.TryGetValue(story.MediaId, out var mediaType))
            {
                result[reference.Id] = new MessageStoryReferenceResponse(reference.StoryId, false, null, null);
                continue;
            }

            var available = story.AuthorUserId == viewerUserId ||
                (!blockedUserIds.Contains(story.AuthorUserId) &&
                 (story.Privacy == PostPrivacy.PUBLIC ||
                  (story.Privacy == PostPrivacy.FRIENDS &&
                   snapshot.FriendUserIds.Contains(story.AuthorUserId))));
            result[reference.Id] = available
                ? new MessageStoryReferenceResponse(story.Id, true, story.Caption, mediaType)
                : new MessageStoryReferenceResponse(story.Id, false, null, null);
        }

        return result;
    }

    private async Task NotifyMessageChangedAsync(Conversation conversation, Guid actorUserId, string eventName, Message message, CancellationToken cancellationToken)
    {
        var recipients = await conversationsService.GetVisibleRecipientUserIdsForMessageAsync(conversation, actorUserId, message.SenderUserId, cancellationToken);
        foreach (var recipient in recipients)
        {
            var blockedUserIds = (await userBlockService.GetAccessSnapshotAsync(recipient, cancellationToken)).BlockedUserIds;
            var response = (await BuildMessageResponsesAsync([message], recipient, blockedUserIds, cancellationToken))[0];
            await messagesHubContext.Clients.User(recipient.ToString()).SendAsync(eventName, response, cancellationToken);
        }
    }

    private static string EncodeMessageCursor(Message message) =>
        MessageCursorCodec.Encode(new MessageCursor(message.CreatedAtUtc, message.Id));
}
