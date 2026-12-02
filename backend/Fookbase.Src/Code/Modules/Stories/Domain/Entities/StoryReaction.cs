using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Stories.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Stories.Entities;

[PrimaryKey(nameof(StoryId), nameof(UserId))]
[Index(nameof(StoryId), nameof(CreatedAtUtc))]
public sealed class StoryReaction : Entity
{
    public Guid StoryId { get; private set; }

    public Story Story { get; private set; } = null!;

    public Guid UserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User User { get; private set; } = null!;

    public StoryReactionType Type { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    private StoryReaction() { }

    public StoryReaction(Guid storyId, Guid userId, StoryReactionType type, DateTimeOffset createdAtUtc)
    {
        StoryId = storyId;
        UserId = userId;
        Type = type;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [StoryId, UserId];

    public void Change(StoryReactionType type, DateTimeOffset updatedAtUtc)
    {
        if (Type == type)
        {
            return;
        }

        Type = type;
        UpdatedAtUtc = updatedAtUtc;
    }
}
