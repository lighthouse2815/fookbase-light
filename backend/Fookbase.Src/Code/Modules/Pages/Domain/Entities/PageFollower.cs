using Volo.Abp.Domain.Entities;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Pages.Entities;

[PrimaryKey(nameof(PageId), nameof(UserId))]
[Index(nameof(UserId), nameof(FollowedAtUtc))]
public sealed class PageFollower : Entity
{
    public Guid PageId { get; private set; }

    public Page Page { get; private set; } = null!;

    public Guid UserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User User { get; private set; } = null!;

    public DateTimeOffset FollowedAtUtc { get; private set; }

    private PageFollower() { }

    public PageFollower(
        Guid pageId,
        Guid userId,
        DateTimeOffset followedAtUtc)
    {
        PageId = pageId;
        UserId = userId;
        FollowedAtUtc = followedAtUtc;
    }

    public override object[] GetKeys() => [PageId, UserId];
}
