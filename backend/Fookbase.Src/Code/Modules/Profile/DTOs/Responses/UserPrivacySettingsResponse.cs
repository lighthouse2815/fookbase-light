namespace Fookbase.Api.Modules.Profile.DTOs.Responses;

public sealed record UserPrivacySettingsResponse(
    string DefaultPostPrivacy,
    string FriendRequestPolicy,
    string FriendListVisibility,
    string FollowListVisibility,
    DateTimeOffset UpdatedAtUtc,
    string BirthdayVisibility);
