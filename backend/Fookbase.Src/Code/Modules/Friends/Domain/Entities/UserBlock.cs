using Volo.Abp.Domain.Entities;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Persistence.Annotations;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Entities;

[PrimaryKey(nameof(BlockerUserId), nameof(BlockedUserId))]
[Index(nameof(BlockedUserId))]
[CheckConstraint("CK_BlockedUsers_DifferentUsers", "\"BlockerUserId\" <> \"BlockedUserId\"")]
public sealed class UserBlock : Entity
{
    public Guid BlockerUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User BlockerUser { get; private set; } = null!;

    public Guid BlockedUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User BlockedUser { get; private set; } = null!;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    private UserBlock() { }

    public UserBlock(
        Guid blockerUserId,
        Guid blockedUserId,
        DateTimeOffset createdAtUtc)
    {
        if (blockerUserId == blockedUserId)
        {
            throw new ArgumentException("A user cannot block themselves.");
        }

        BlockerUserId = blockerUserId;
        BlockedUserId = blockedUserId;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [BlockerUserId, BlockedUserId];
}
