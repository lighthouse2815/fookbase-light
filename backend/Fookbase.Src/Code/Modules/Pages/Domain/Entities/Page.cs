using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Pages.Common;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Pages.Entities;

[Index(nameof(Username), IsUnique = true)]
[Index(nameof(Status), nameof(Name), nameof(Id))]
[Index(nameof(CreatedByUserId), nameof(CreatedAtUtc))]
public sealed class Page : Entity
{
    [Key]
    public Guid Id { get; private set; }

    [Required]
    [MaxLength(120)]
    public string Name { get; private set; } = string.Empty;

    [Required]
    [MaxLength(50)]
    [Column(TypeName = "citext")]
    public string Username { get; private set; } = string.Empty;

    [Required]
    [MaxLength(80)]
    public string Category { get; private set; } = string.Empty;

    [MaxLength(2_000)]
    public string? Bio { get; private set; }

    public Guid? AvatarMediaId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public MediaAsset? AvatarMedia { get; private set; }

    public Guid? CoverMediaId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public MediaAsset? CoverMedia { get; private set; }

    public PageStatus Status { get; private set; }

    public int FollowerCount { get; private set; }

    public Guid CreatedByUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User CreatedByUser { get; private set; } = null!;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? UpdatedAtUtc { get; private set; }

    [ConcurrencyCheck]
    public DateTimeOffset? DeletedAtUtc { get; private set; }

    [ConcurrencyCheck]
    public DateTimeOffset? ModerationRestrictedAtUtc { get; private set; }

    public ICollection<PageMember> Members { get; private set; } = new List<PageMember>();

    public ICollection<PageFollower> Followers { get; private set; } = new List<PageFollower>();

    public ICollection<PageRoleInvitation> RoleInvitations { get; private set; } = new List<PageRoleInvitation>();

    internal void SetModerationRestriction(bool restricted, DateTimeOffset now) =>
        ModerationRestrictedAtUtc = restricted ? now : null;

    private Page() { }

    public Page(
        Guid id,
        string name,
        string username,
        string category,
        string? bio,
        Guid createdByUserId,
        DateTimeOffset createdAtUtc,
        Guid? avatarMediaId = null,
        Guid? coverMediaId = null)
    {
        Id = id;
        Name = PageNormalization.NormalizeName(name);
        Username = PageNormalization.NormalizeUsername(username);
        Category = PageNormalization.NormalizeCategory(category);
        Bio = PageNormalization.NormalizeBio(bio);
        AvatarMediaId = avatarMediaId;
        CoverMediaId = coverMediaId;
        CreatedByUserId = createdByUserId;
        Status = PageStatus.UNPUBLISHED;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [Id];

    public void Update(string name, string username, string category, string? bio, DateTimeOffset updatedAtUtc)
    {
        EnsureActive();
        Name = PageNormalization.NormalizeName(name);
        Username = PageNormalization.NormalizeUsername(username);
        Category = PageNormalization.NormalizeCategory(category);
        Bio = PageNormalization.NormalizeBio(bio);
        UpdatedAtUtc = updatedAtUtc;
    }

    public void SetMedia(Guid? avatarMediaId, Guid? coverMediaId, DateTimeOffset updatedAtUtc)
    {
        EnsureActive();
        AvatarMediaId = avatarMediaId;
        CoverMediaId = coverMediaId;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void Publish(DateTimeOffset updatedAtUtc)
    {
        EnsureActive();
        Status = PageStatus.PUBLISHED;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void Unpublish(DateTimeOffset updatedAtUtc)
    {
        EnsureActive();
        Status = PageStatus.UNPUBLISHED;
        UpdatedAtUtc = updatedAtUtc;
    }

    public void Delete(DateTimeOffset deletedAtUtc)
    {
        EnsureActive();
        DeletedAtUtc = deletedAtUtc;
        AvatarMediaId = null;
        CoverMediaId = null;
        UpdatedAtUtc = deletedAtUtc;
    }

    private void EnsureActive()
    {
        if (DeletedAtUtc is not null)
        {
            throw new InvalidOperationException("A deleted page cannot be changed.");
        }
    }
}
