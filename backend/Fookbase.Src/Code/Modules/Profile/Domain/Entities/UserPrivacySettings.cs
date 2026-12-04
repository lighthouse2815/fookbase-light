using System.ComponentModel;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Profile.Entities;

public sealed class UserPrivacySettings : Entity
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public Guid UserId { get; private set; }

    public User User { get; private set; } = null!;

    [Required]
    public PostPrivacy DefaultPostPrivacy { get; private set; } = PostPrivacy.PUBLIC;

    [Required]
    public FriendRequestPolicy FriendRequestPolicy { get; private set; } = FriendRequestPolicy.EVERYONE;

    [Required]
    public RelationshipListVisibility FriendListVisibility { get; private set; } = RelationshipListVisibility.PUBLIC;

    [Required]
    public RelationshipListVisibility FollowListVisibility { get; private set; } = RelationshipListVisibility.PUBLIC;

    [DefaultValue(BirthdayVisibility.ONLY_ME)]
    public BirthdayVisibility BirthdayVisibility { get; private set; } = BirthdayVisibility.ONLY_ME;

    [Required]
    public DateTimeOffset CreatedAtUtc { get; private set; }

    [Required]
    public DateTimeOffset UpdatedAtUtc { get; private set; }

    private UserPrivacySettings() { }

    public UserPrivacySettings(Guid userId, DateTimeOffset now)
    {
        UserId = userId;
        CreatedAtUtc = now;
        UpdatedAtUtc = now;
    }

    public override object[] GetKeys() => [UserId];

    public void Update(
        DateTimeOffset now,
        PostPrivacy? defaultPostPrivacy = null,
        FriendRequestPolicy? friendRequestPolicy = null,
        RelationshipListVisibility? friendListVisibility = null,
        RelationshipListVisibility? followListVisibility = null,
        BirthdayVisibility? birthdayVisibility = null)
    {
        if (defaultPostPrivacy is { } postPrivacy)
        {
            DefaultPostPrivacy = postPrivacy;
        }

        if (friendRequestPolicy is { } requestPolicy)
        {
            FriendRequestPolicy = requestPolicy;
        }

        if (friendListVisibility is { } friendsVisibility)
        {
            FriendListVisibility = friendsVisibility;
        }

        if (followListVisibility is { } followsVisibility)
        {
            FollowListVisibility = followsVisibility;
        }

        if (birthdayVisibility is { } birthdayAudience)
        {
            BirthdayVisibility = birthdayAudience;
        }

        UpdatedAtUtc = now;
    }
}
