using Volo.Abp.Domain.Entities;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Pages.Entities;

[PrimaryKey(nameof(PageId), nameof(UserId))]
[Index(nameof(UserId), nameof(PageId))]
[Index(nameof(PageId), nameof(Role))]
public sealed class PageMember : Entity
{
    public Guid PageId { get; private set; }

    public Page Page { get; private set; } = null!;

    public Guid UserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User User { get; private set; } = null!;

    public PageRole Role { get; private set; }

    public DateTimeOffset JoinedAtUtc { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    private PageMember() { }

    public PageMember(
        Guid pageId,
        Guid userId,
        PageRole role,
        DateTimeOffset joinedAtUtc)
    {
        PageId = pageId;
        UserId = userId;
        Role = role;
        JoinedAtUtc = joinedAtUtc;
    }

    public override object[] GetKeys() => [PageId, UserId];

    public void ChangeRole(PageRole role, DateTimeOffset updatedAtUtc)
    {
        Role = role;
        UpdatedAtUtc = updatedAtUtc;
    }
}
