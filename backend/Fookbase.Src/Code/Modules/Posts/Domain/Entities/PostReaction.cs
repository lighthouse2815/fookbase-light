using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Posts.Entities;

[PrimaryKey(nameof(PostId), nameof(UserId))]
[Index(nameof(PostId), nameof(Type))]
[Index(nameof(UserId), nameof(CreatedAtUtc), nameof(PostId))]
public sealed class PostReaction : Entity
{
    public Guid PostId { get; private set; }

    public Post Post { get; private set; } = null!;

    public Guid UserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User User { get; private set; } = null!;

    public ReactionType Type { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    private PostReaction() { }

    public PostReaction(
        Guid postId,
        Guid userId,
        ReactionType type,
        DateTimeOffset createdAtUtc)
    {
        PostId = postId;
        UserId = userId;
        Type = type;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [PostId, UserId];

    public void ChangeTo(ReactionType type, DateTimeOffset updatedAtUtc)
    {
        Type = type;
        UpdatedAtUtc = updatedAtUtc;
    }
}
