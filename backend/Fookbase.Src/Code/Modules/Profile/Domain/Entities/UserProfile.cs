using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Profile.Entities;

public sealed class UserProfile : Entity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public Guid UserId { get; private set; }

    public User User { get; private set; } = null!;

    [Required]
    [MaxLength(20)]
    public string DisplayName { get; private set; } = string.Empty;

    [MaxLength(500)]
    public string? Bio { get; private set; }

    public Guid? AvatarMediaId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public MediaAsset? AvatarMedia { get; private set; }

    public Guid? CoverMediaId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public MediaAsset? CoverMedia { get; private set; }

    public DateOnly DateOfBirth { get; private set; }

    [DefaultValue(Gender.PREFER_NOT_TO_SAY)]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public Gender Gender { get; private set; }

    [MaxLength(100)]
    public string? CurrentCity { get; private set; }

    [MaxLength(100)]
    public string? Hometown { get; private set; }

    [MaxLength(150)]
    public string? Workplace { get; private set; }

    [MaxLength(150)]
    public string? Education { get; private set; }

    [MaxLength(2048)]
    public string? Website { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    private UserProfile() { }

    public UserProfile(
        Guid userId,
        DateOnly dateOfBirth,
        Gender gender,
        DateTimeOffset createdAt,
        string? displayName = null)
    {
        UserId = userId;
        DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Người dùng" : displayName.Trim();
        DateOfBirth = dateOfBirth;
        Gender = gender;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public override object[] GetKeys() => [UserId];

    public bool SetAvatar(Guid mediaId, DateTimeOffset updatedAt)
    {
        var changed = AvatarMediaId != mediaId;
        AvatarMediaId = mediaId;
        UpdatedAt = updatedAt;
        return changed;
    }

    public bool SetCover(Guid mediaId, DateTimeOffset updatedAt)
    {
        var changed = CoverMediaId != mediaId;
        CoverMediaId = mediaId;
        UpdatedAt = updatedAt;
        return changed;
    }

    public void Update(
        string? displayName,
        string? bio,
        DateOnly? dateOfBirth,
        string? currentCity,
        string? hometown,
        string? workplace,
        string? education,
        string? website,
        DateTimeOffset updatedAt)
    {
        if (displayName is not null)
        {
            DisplayName = displayName.Trim();
        }

        if (bio is not null)
        {
            Bio = TextNormalization.NormalizeOptionalText(bio);
        }

        if (dateOfBirth is { } birthDate)
        {
            DateOfBirth = birthDate;
        }

        if (currentCity is not null)
        {
            CurrentCity = TextNormalization.NormalizeOptionalText(currentCity);
        }

        if (hometown is not null)
        {
            Hometown = TextNormalization.NormalizeOptionalText(hometown);
        }

        if (workplace is not null)
        {
            Workplace = TextNormalization.NormalizeOptionalText(workplace);
        }

        if (education is not null)
        {
            Education = TextNormalization.NormalizeOptionalText(education);
        }

        if (website is not null)
        {
            Website = TextNormalization.NormalizeOptionalText(website);
        }

        UpdatedAt = updatedAt;
    }
}
