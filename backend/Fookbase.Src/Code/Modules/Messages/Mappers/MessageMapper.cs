using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Messages.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Messages.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class MessageMapper
{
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
                ? attachments.OrderBy(attachment => attachment.SortOrder).Select(MessageAttachmentMapper.ToAttachmentResponse).ToArray()
                : [],
            reactions: message.DeletedAtUtc is null ? reactions.Select(MessageReactionMapper.ToReactionResponse).ToArray() : [],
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

    private static string? VisibleContent(Message message) => message.DeletedAtUtc is null ? message.Content : null;

    private static string MapMessageType(MessageType value) => value.ToString().ToLowerInvariant();
}
