using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Entities;
using Fookbase.Api.Modules.Messages.Mappers;
using Fookbase.Api.Modules.Messages.Repositories;
using Fookbase.Api.Modules.Posts.Domain.Enums;

namespace Fookbase.Api.Modules.Messages.Services;

public sealed class MessageResponseLoader(
    MessagesRepository messagesRepository,
    MessageAttachmentsRepository messageAttachmentsRepository,
    MessageReactionsRepository messageReactionsRepository,
    UserBlockService userBlockService)
{
    internal async Task<IReadOnlyList<MessageResponse>> BuildMessageResponsesAsync(
        IEnumerable<Message> source,
        Guid viewerUserId,
        IReadOnlySet<Guid> blockedUserIds,
        CancellationToken cancellationToken)
    {
        var messages = source.ToArray();
        if (messages.Length == 0) return [];
        var ids = messages.Select(message => message.Id).ToArray();
        var replyIds = messages.Where(message => message.ReplyToMessageId is not null).Select(message => message.ReplyToMessageId!.Value).Distinct().ToArray();
        var attachments = await messageAttachmentsRepository.LoadAttachmentsAsync(ids, cancellationToken);
        var reactions = await messageReactionsRepository.LoadReactionsAsync(ids, blockedUserIds, cancellationToken);
        var replies = replyIds.Length == 0 ? [] : await messagesRepository.LoadRepliesAsync(replyIds, blockedUserIds, cancellationToken);
        var stories = await LoadStoryReferencesAsync(messages, viewerUserId, blockedUserIds, cancellationToken);
        return messages.Select(message => MessageMapper.ToMessageResponse(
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
}
