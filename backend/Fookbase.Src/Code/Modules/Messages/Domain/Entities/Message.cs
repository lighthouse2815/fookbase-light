using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Messages.Domain.Enums;
using Fookbase.Api.Modules.Stories.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Messages.Entities;

[Index(nameof(ConversationId), nameof(CreatedAtUtc), nameof(Id))]
[Index(nameof(ReplyToMessageId))]
[Index(nameof(StoryId))]
public sealed class Message : Entity
{
    [Key]
    public Guid Id { get; private set; }

    public Guid ConversationId { get; private set; }

    public Guid SenderUserId { get; private set; }

    public MessageType Type { get; private set; }

    [MaxLength(5_000)]
    public string? Content { get; private set; }

    public Guid? ReplyToMessageId { get; private set; }

    public Guid? StoryId { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? EditedAtUtc { get; private set; }

    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public DateTimeOffset? ReadAtUtc { get; private set; }

    public Conversation Conversation { get; private set; } = null!;

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User SenderUser { get; private set; } = null!;

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Message? ReplyToMessage { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public Story? Story { get; private set; }

    public ICollection<MessageAttachment> Attachments { get; private set; } = new List<MessageAttachment>();

    public ICollection<MessageReaction> Reactions { get; private set; } = new List<MessageReaction>();

    public ICollection<MessageNotification> Notifications { get; private set; } = new List<MessageNotification>();

    private Message() { }

    public Message(
        Guid id,
        Guid conversationId,
        Guid senderUserId,
        MessageType type,
        string? content,
        Guid? replyToMessageId,
        DateTimeOffset createdAtUtc,
        Guid? storyId = null)
    {
        Id = id;
        ConversationId = conversationId;
        SenderUserId = senderUserId;
        Type = type;
        Content = content;
        ReplyToMessageId = replyToMessageId;
        CreatedAtUtc = createdAtUtc;
        StoryId = storyId;
    }

    public override object[] GetKeys() => [Id];

    public void MarkRead(DateTimeOffset readAtUtc) => ReadAtUtc ??= readAtUtc;

    public void Edit(string content, DateTimeOffset editedAtUtc)
    {
        if (DeletedAtUtc is not null || Type != MessageType.TEXT)
        {
            throw new InvalidOperationException("Only active text messages can be edited.");
        }

        Content = content;
        EditedAtUtc = editedAtUtc;
    }

    public void Delete(DateTimeOffset deletedAtUtc)
    {
        if (DeletedAtUtc is not null)
        {
            return;
        }

        Content = null;
        DeletedAtUtc = deletedAtUtc;
    }
}
