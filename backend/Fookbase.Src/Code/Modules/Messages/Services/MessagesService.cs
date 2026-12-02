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
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Shared.Common;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class MessagesService(
    MessagesRepository repository,
    ConversationsService conversations,
    FookbaseUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IHubContext<MessagesHub> hubContext,
    RelationshipQueryService relationshipQueries,
    MediaService mediaService,
    MediaReadService mediaRead,
    PushNotificationService pushNotifications)
{
    public const int MaximumLimit = 100;
    public const int MaximumContentLength = 5_000;

    internal static ApplicationError MessageNotFoundError { get; } =
        new("message_not_found", "The message was not found.", ApplicationErrorType.NOT_FOUND);

    public async Task<ApplicationResult<MessageHistoryResponse>> GetMessagesAsync(Guid actorUserId, Guid conversationId, string? before, int limit, CancellationToken cancellationToken = default)
    {
        var cursor = string.IsNullOrWhiteSpace(before) ? null : MessageCursorCodec.Decode<MessageCursor>(before);
        var access = await conversations.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<MessageHistoryResponse>.Failure(access.Error!);
        var relationshipError = await conversations.ValidateConversationRelationshipAsync(access.Value!.Conversation, actorUserId, cancellationToken);
        if (relationshipError is not null) return ApplicationResult<MessageHistoryResponse>.Failure(relationshipError);
        var blockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var query = repository.QueryVisibleConversationMessages(conversationId, blockedUserIds);
        if (cursor is not null)
            query = query.Where(message => message.CreatedAtUtc < cursor.CreatedAtUtc ||
                (message.CreatedAtUtc == cursor.CreatedAtUtc && message.Id.CompareTo(cursor.MessageId) < 0));
        var candidates = await query.OrderByDescending(message => message.CreatedAtUtc).ThenByDescending(message => message.Id).Take(limit + 1).ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToArray();
        var items = (await BuildMessageResponsesAsync(page, actorUserId, blockedUserIds, cancellationToken)).Reverse().ToArray();
        return ApplicationResult<MessageHistoryResponse>.Success(new MessageHistoryResponse(items,
            candidates.Count > limit && page.Length > 0 ? EncodeMessageCursor(page[^1]) : null, candidates.Count > limit));
    }

    public async Task<ApplicationResult<bool>> MarkConversationReadAsync(Guid actorUserId, Guid conversationId, MarkConversationReadRequest request, CancellationToken cancellationToken = default)
    {
        var access = await conversations.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<bool>.Failure(access.Error!);
        var (conversation, participant) = access.Value!;
        var relationshipError = await conversations.ValidateConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        if (relationshipError is not null) return ApplicationResult<bool>.Failure(relationshipError);
        var blockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var lastRead = request.LastReadMessageId is null
            ? await repository.FindLatestVisibleMessageAsync(conversationId, blockedUserIds, cancellationToken)
            : await repository.FindVisibleMessageForUpdateAsync(conversationId, request.LastReadMessageId.Value, blockedUserIds, cancellationToken);
        if (lastRead is null)
        {
            return ApplicationResult<bool>.Failure(new ApplicationError(
                "message_not_found", "The message was not found in this conversation.", ApplicationErrorType.NOT_FOUND));
        }
        var now = timeProvider.GetUtcNow();
        if (!participant.AdvanceReadCursor(lastRead.Id, lastRead.CreatedAtUtc, now)) return ApplicationResult<bool>.Success(true);
        if (conversation.Type == ConversationType.DIRECT)
        {
            await repository.MarkMessagesReadAsync(conversationId, actorUserId, lastRead, now, cancellationToken);
        }
        await repository.MarkMessageNotificationsReadAsync(actorUserId, conversationId, lastRead, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var response = new MessagesReadResponse(conversationId, actorUserId, lastRead.Id, now);
        await conversations.NotifyActiveParticipantsAsync(conversation, actorUserId, "ReadCursorAdvanced", response, cancellationToken);
        await conversations.NotifyActiveParticipantsAsync(conversation, actorUserId, "MessagesRead", response, cancellationToken);
        return ApplicationResult<bool>.Success(true);
    }

    public Task<ApplicationResult<MessageResponse>> SendMessageAsync(
        Guid actorUserId,
        Guid conversationId,
        SendMessageRequest request,
        CancellationToken cancellationToken = default) =>
        SendMessageCoreAsync(actorUserId, conversationId, request, null, cancellationToken);

    public async Task<ApplicationResult<MessageResponse>> SendStoryReplyAsync(
        Guid actorUserId,
        Guid storyAuthorUserId,
        Guid storyId,
        string? content,
        CancellationToken cancellationToken = default)
    {
        var conversation = await conversations.GetOrCreateDirectConversationAsync(
            actorUserId, storyAuthorUserId, cancellationToken);
        if (!conversation.Succeeded)
        {
            return ApplicationResult<MessageResponse>.Failure(conversation.Error!);
        }

        return await SendMessageCoreAsync(
            actorUserId,
            conversation.Value!.Id,
            new SendMessageRequest(content),
            storyId,
            cancellationToken);
    }

    private async Task<ApplicationResult<MessageResponse>> SendMessageCoreAsync(
        Guid actorUserId,
        Guid conversationId,
        SendMessageRequest request,
        Guid? storyId,
        CancellationToken cancellationToken)
    {
        var attachmentIds = request.MediaIds?.ToArray() ?? [];
        var content = request.Content?.Trim();
        var access = await conversations.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<MessageResponse>.Failure(access.Error!);
        var conversation = access.Value!.Conversation;
        var relationshipError = await conversations.ValidateConversationRelationshipAsync(conversation, actorUserId, cancellationToken);
        if (relationshipError is not null) return ApplicationResult<MessageResponse>.Failure(relationshipError);
        if (request.ReplyToMessageId is not null)
        {
            var replyTo = await repository.FindConversationMessageAsync(conversationId, request.ReplyToMessageId.Value, cancellationToken);
            if (replyTo is null)
            {
                return ApplicationResult<MessageResponse>.Failure(new ApplicationError(
                    "invalid_reply", "A reply must reference a message in the same conversation.", ApplicationErrorType.VALIDATION));
            }
            var replyVisibilityError = await conversations.ValidateMessageVisibilityAsync(actorUserId, replyTo, cancellationToken);
            if (replyVisibilityError is not null) return ApplicationResult<MessageResponse>.Failure(replyVisibilityError);
        }
        if (attachmentIds.Length > 0)
        {
            var media = await mediaService.ValidatePostMediaAsync(actorUserId, attachmentIds, cancellationToken);
            if (!media.Succeeded) return ApplicationResult<MessageResponse>.Failure(media.Error!);
        }
        var now = timeProvider.GetUtcNow();
        var message = new Message(Guid.NewGuid(), conversationId, actorUserId, attachmentIds.Length == 0 ? MessageType.TEXT : MessageType.MEDIA,
            string.IsNullOrWhiteSpace(content) ? null : content, request.ReplyToMessageId, now, storyId);
        conversation.RecordMessage(now);
        await repository.InsertAsync(message, cancellationToken: cancellationToken);
        repository.AddMessageAttachments(attachmentIds.Select((mediaId, index) => new MessageAttachment(message.Id, mediaId, index)));
        var recipients = await conversations.GetVisibleRecipientUserIdsAsync(conversation, actorUserId, cancellationToken);
        var recipientParticipants = await repository.LoadRecipientParticipantsAsync(conversationId, recipients, cancellationToken);
        foreach (var recipient in recipientParticipants)
        {
            recipient.MarkDelivered(message.Id);
            repository.AddMessageNotification(new MessageNotification(Guid.NewGuid(), recipient.UserId, conversationId, message.Id, now));
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var actorBlockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var response = (await BuildMessageResponsesAsync([message], actorUserId, actorBlockedUserIds, cancellationToken))[0];
        foreach (var recipient in recipients)
        {
            var recipientBlockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(recipient, cancellationToken)).BlockedUserIds;
            var recipientResponse = (await BuildMessageResponsesAsync([message], recipient, recipientBlockedUserIds, cancellationToken))[0];
            var sidebar = await conversations.BuildConversationResponseAsync(conversation, recipient, cancellationToken);
            await hubContext.Clients.User(recipient.ToString()).SendAsync("MessageReceived", new IncomingMessageResponse(sidebar, recipientResponse), cancellationToken);
            await hubContext.Clients.User(recipient.ToString()).SendAsync("MessageCreated", recipientResponse, cancellationToken);
        }
        await pushNotifications.SendMessageAsync(recipients, conversationId, cancellationToken);
        return ApplicationResult<MessageResponse>.Success(response);
    }

    public async Task<ApplicationResult<MessageResponse>> EditMessageAsync(Guid actorUserId, Guid messageId, EditMessageRequest request, CancellationToken cancellationToken = default)
    {
        var content = request.Content.Trim();
        var message = await repository.FindMessageForUpdateAsync(messageId, cancellationToken);
        if (message is null) return ApplicationResult<MessageResponse>.Failure(MessageNotFoundError);
        var access = await conversations.GetActiveConversationAccessAsync(actorUserId, message.ConversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<MessageResponse>.Failure(access.Error!);
        if (message.SenderUserId != actorUserId) return ApplicationResult<MessageResponse>.Failure(ConversationsService.AccessDeniedError);
        try
        {
            message.Edit(content, timeProvider.GetUtcNow());
        }
        catch (InvalidOperationException)
        {
            return ApplicationResult<MessageResponse>.Failure(new ApplicationError(
                "message_cannot_be_edited", "Only active text messages can be edited.", ApplicationErrorType.CONFLICT));
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        var actorBlockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var response = (await BuildMessageResponsesAsync([message], actorUserId, actorBlockedUserIds, cancellationToken))[0];
        await NotifyMessageChangedAsync(access.Value!.Conversation, actorUserId, "MessageEdited", message, cancellationToken);
        return ApplicationResult<MessageResponse>.Success(response);
    }

    public async Task<ApplicationResult<bool>> DeleteMessageAsync(Guid actorUserId, Guid messageId, CancellationToken cancellationToken = default)
    {
        var message = await repository.FindMessageForUpdateAsync(messageId, cancellationToken);
        if (message is null) return ApplicationResult<bool>.Failure(MessageNotFoundError);
        var access = await conversations.GetActiveConversationAccessAsync(actorUserId, message.ConversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<bool>.Failure(access.Error!);
        if (message.SenderUserId != actorUserId) return ApplicationResult<bool>.Failure(ConversationsService.AccessDeniedError);
        message.Delete(timeProvider.GetUtcNow());
        await repository.DeleteMessageAttachmentsAsync(messageId, cancellationToken);
        await repository.DeleteMessageReactionsAsync(messageId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await conversations.NotifyActiveParticipantsAsync(access.Value!.Conversation, actorUserId, "MessageDeleted", new { MessageId = message.Id, ConversationId = message.ConversationId, DeletedAtUtc = message.DeletedAtUtc }, cancellationToken);
        return ApplicationResult<bool>.Success(true);
    }

    public async Task<ApplicationResult<IReadOnlyList<MessageResponse>>> SearchMessagesAsync(Guid actorUserId, Guid conversationId, string queryText, CancellationToken cancellationToken = default)
    {
        var query = queryText.Trim();
        var access = await conversations.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded) return ApplicationResult<IReadOnlyList<MessageResponse>>.Failure(access.Error!);
        var relationshipError = await conversations.ValidateConversationRelationshipAsync(access.Value!.Conversation, actorUserId, cancellationToken);
        if (relationshipError is not null) return ApplicationResult<IReadOnlyList<MessageResponse>>.Failure(relationshipError);
        var blocked = (await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var messages = await repository.SearchConversationMessagesAsync(conversationId, blocked, query, cancellationToken);
        return ApplicationResult<IReadOnlyList<MessageResponse>>.Success(await BuildMessageResponsesAsync(messages, actorUserId, blocked, cancellationToken));
    }

    public async Task<ApplicationResult<MediaReadUrlResponse>> CreateMessageMediaReadUrlAsync(Guid actorUserId, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var blockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken)).BlockedUserIds;
        var candidates = await repository.FindMediaConversationIdsAsync(actorUserId, mediaId, blockedUserIds, cancellationToken);
        var authorized = false;
        foreach (var conversation in candidates)
        {
            if (await conversations.ValidateConversationRelationshipAsync(conversation, actorUserId, cancellationToken) is null)
            {
                authorized = true;
                break;
            }
        }
        if (!authorized)
        {
            return ApplicationResult<MediaReadUrlResponse>.Failure(new ApplicationError(
                "media_access_denied", "You do not have access to this conversation media.", ApplicationErrorType.FORBIDDEN));
        }
        return await mediaRead.CreateReadUrlAsync(mediaId, cancellationToken);
    }

    public async Task<ApplicationResult<PagedResponse<IncomingMessageResponse>>> GetUnreadNotificationsAsync(Guid actorUserId, int offset, int limit, CancellationToken cancellationToken = default)
    {
        var accessSnapshot = await relationshipQueries.GetAccessSnapshotAsync(actorUserId, cancellationToken);
        var blocked = accessSnapshot.BlockedUserIds;
        var permittedDirectUsers = accessSnapshot.FriendUserIds.Except(blocked).ToArray();
        var query = repository.QueryUnreadNotifications(actorUserId, blocked, permittedDirectUsers);
        var total = await query.CountAsync(cancellationToken);
        var notifications = await query.OrderByDescending(notification => notification.CreatedAtUtc).Skip(offset).Take(limit).ToListAsync(cancellationToken);
        var conversationIds = notifications.Select(notification => notification.ConversationId).Distinct().ToArray();
        var messageIds = notifications.Select(notification => notification.MessageId).Distinct().ToArray();
        var conversationMap = await repository.LoadConversationsAsync(conversationIds, cancellationToken);
        var messageMap = (await repository.LoadMessagesByIdAsync(messageIds, cancellationToken)).ToDictionary(message => message.Id);
        var participants = await conversations.LoadParticipantMapAsync(conversationIds, cancellationToken);
        var unread = await conversations.GetUnreadCountsAsync(actorUserId, conversationIds, blocked, cancellationToken);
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
        return ApplicationResult<PagedResponse<IncomingMessageResponse>>.Success(new PagedResponse<IncomingMessageResponse>(items, offset, limit, total));
    }

    public async Task NotifyTypingAsync(Guid actorUserId, Guid conversationId, CancellationToken cancellationToken = default)
    {
        var access = await conversations.GetActiveConversationAccessAsync(actorUserId, conversationId, cancellationToken);
        if (!access.Succeeded || await conversations.ValidateConversationRelationshipAsync(access.Value!.Conversation, actorUserId, cancellationToken) is not null) return;
        var typing = new MessageTypingResponse(conversationId, actorUserId);
        await conversations.NotifyActiveParticipantsAsync(access.Value.Conversation, actorUserId, "TypingChanged", new { typing.ConversationId, typing.SenderUserId, IsTyping = true }, cancellationToken);
        await conversations.NotifyActiveParticipantsAsync(access.Value.Conversation, actorUserId, "TypingStarted", typing, cancellationToken);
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
        var attachments = await repository.LoadAttachmentsAsync(ids, cancellationToken);
        var reactions = await repository.LoadReactionsAsync(ids, blockedUserIds, cancellationToken);
        var replies = replyIds.Length == 0 ? [] : await repository.LoadRepliesAsync(replyIds, blockedUserIds, cancellationToken);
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
        var now = timeProvider.GetUtcNow();
        var stories = await repository.LoadStoriesAsync(storyIds, now, cancellationToken);
        var snapshot = await relationshipQueries.GetAccessSnapshotAsync(viewerUserId, cancellationToken);
        var mediaIds = stories.Values.Select(story => story.MediaId).Distinct().ToArray();
        var mediaTypes = mediaIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await repository.LoadMediaTypesAsync(mediaIds, cancellationToken);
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
        var recipients = await conversations.GetVisibleRecipientUserIdsForMessageAsync(conversation, actorUserId, message.SenderUserId, cancellationToken);
        foreach (var recipient in recipients)
        {
            var blockedUserIds = (await relationshipQueries.GetAccessSnapshotAsync(recipient, cancellationToken)).BlockedUserIds;
            var response = (await BuildMessageResponsesAsync([message], recipient, blockedUserIds, cancellationToken))[0];
            await hubContext.Clients.User(recipient.ToString()).SendAsync(eventName, response, cancellationToken);
        }
    }

    private static string EncodeMessageCursor(Message message) =>
        MessageCursorCodec.Encode(new MessageCursor(message.CreatedAtUtc, message.Id));
}
