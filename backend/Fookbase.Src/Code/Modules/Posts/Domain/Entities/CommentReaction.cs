using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Posts.Entities;

[PrimaryKey(nameof(CommentId), nameof(UserId))]
[Index(nameof(CommentId), nameof(Type))]
public sealed class CommentReaction : Entity
{
    public Guid CommentId { get; private set; }

    public Comment Comment { get; private set; } = null!;

    public Guid UserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User User { get; private set; } = null!;

    public ReactionType Type { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    private CommentReaction() { }

    public CommentReaction(
        Guid commentId,
        Guid userId,
        ReactionType type,
        DateTimeOffset createdAtUtc)
    {
        CommentId = commentId;
        UserId = userId;
        Type = type;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [CommentId, UserId];

    public void ChangeTo(ReactionType type, DateTimeOffset updatedAtUtc)
    {
        Type = type;
        UpdatedAtUtc = updatedAtUtc;
    }
}
