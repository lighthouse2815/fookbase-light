using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Persistence.Annotations;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Entities;

[Index(nameof(User1Id), nameof(User2Id), IsUnique = true)]
[Index(nameof(User1Id))]
[Index(nameof(User2Id))]
[CheckConstraint("CK_Friendships_CanonicalPair", "\"User1Id\" < \"User2Id\"")]
public sealed class Friendship : Entity
{
    [Key]
    public Guid Id { get; private set; }

    public Guid User1Id { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User User1 { get; private set; } = null!;

    public Guid User2Id { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User User2 { get; private set; } = null!;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    private Friendship() { }

    public Friendship(
        Guid firstUserId,
        Guid secondUserId,
        DateTimeOffset createdAtUtc)
    {
        var pair = UserPair.Create(firstUserId, secondUserId);
        Id = Guid.NewGuid();
        User1Id = pair.UserId1;
        User2Id = pair.UserId2;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [Id];

    public bool Contains(Guid userId) => User1Id == userId || User2Id == userId;

    public Guid OtherUserId(Guid userId) =>
        User1Id == userId
            ? User2Id
            : User2Id == userId
                ? User1Id
                : throw new UnauthorizedAccessException("The user is not part of this friendship.");
}
