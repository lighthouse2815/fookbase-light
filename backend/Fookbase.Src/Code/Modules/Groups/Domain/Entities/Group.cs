using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Persistence.Annotations;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Groups.Entities;

[Index(nameof(Privacy), nameof(Name))]
[IndexFilter("\"DeletedAtUtc\" IS NULL", nameof(Privacy), nameof(Name))]
[Index(nameof(OwnerUserId), nameof(CreatedAtUtc))]
[IndexFilter("\"DeletedAtUtc\" IS NULL", nameof(OwnerUserId), nameof(CreatedAtUtc))]
public sealed class Group : Entity
{
    public const int MaximumDescriptionLength = 2_000;

    [Key]
    public Guid Id { get; private set; }

    [Required]
    [MaxLength(120)]
    public string Name { get; private set; } = string.Empty;

    [MaxLength(MaximumDescriptionLength)]
    public string? Description { get; private set; }

    public GroupPrivacy Privacy { get; private set; }

    public int MemberCount { get; private set; }

    public Guid OwnerUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User OwnerUser { get; private set; } = null!;

    public Guid? CoverMediaId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public MediaAsset? CoverMedia { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    [ConcurrencyCheck]
    public DateTimeOffset? DeletedAtUtc { get; private set; }

    [ConcurrencyCheck]
    public DateTimeOffset? ModerationRestrictedAtUtc { get; private set; }

    public ICollection<GroupMember> Members { get; private set; } = [];

    public ICollection<GroupJoinRequest> JoinRequests { get; private set; } = [];

    public ICollection<GroupInvite> Invites { get; private set; } = [];

    public ICollection<GroupRule> Rules { get; private set; } = [];

    private Group() { }

    public Group(
        Guid id,
        string name,
        string? description,
        GroupPrivacy privacy,
        Guid ownerUserId,
        DateTimeOffset createdAtUtc)
    {
        Id = id;
        Name = name.Trim();
        Description = TextNormalization.NormalizeOptionalText(description);
        Privacy = privacy;
        OwnerUserId = ownerUserId;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [Id];

    public void Update(string name, string? description, GroupPrivacy privacy, DateTimeOffset updatedAtUtc)
    {
        EnsureActive();
        Name = name.Trim();
        Description = TextNormalization.NormalizeOptionalText(description);
        Privacy = privacy;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void SetCover(Guid? coverMediaId, DateTimeOffset updatedAtUtc)
    {
        EnsureActive();
        CoverMediaId = coverMediaId;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void TransferOwnership(Guid ownerUserId, DateTimeOffset updatedAtUtc)
    {
        EnsureActive();
        OwnerUserId = ownerUserId;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void Delete(DateTimeOffset deletedAtUtc)
    {
        EnsureActive();
        DeletedAtUtc = deletedAtUtc;
        CoverMediaId = null;
        UpdatedAtUtc = deletedAtUtc;
    }

    internal void SetModerationRestriction(bool restricted, DateTimeOffset now)
    {
        EnsureActive();
        ModerationRestrictedAtUtc = restricted ? now : null;
    }

    private void EnsureActive()
    {
        if (DeletedAtUtc is not null)
        {
            throw new InvalidOperationException("A deleted group cannot be changed.");
        }
    }
}
