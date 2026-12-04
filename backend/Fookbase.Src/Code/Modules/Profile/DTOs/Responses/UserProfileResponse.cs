namespace Fookbase.Api.Modules.Profile.DTOs.Responses;

public sealed record UserProfileResponse(
    Guid UserId,
    string Username,
    string DisplayName,
    string? Bio,
    string? AvatarUrl,
    string? CoverUrl,
    DateOnly? DateOfBirth,
    string? CurrentCity,
    DateTimeOffset CreatedAt,
    int FollowerCount,
    int FollowingCount,
    bool? IsFollowing,
    bool? IsFollowedBy,
    string? FriendshipState,
    BirthdayResponse? Birthday = null,
    string? BirthdayVisibility = null,
    string? Hometown = null,
    string? Workplace = null,
    string? Education = null,
    string? Website = null);
