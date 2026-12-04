namespace Fookbase.Api.Modules.Profile.DTOs.Responses;

public sealed record UserProfileResponse(
    Guid UserId,
    string DisplayName,
    string? Bio,
    string AvatarUrl,
    string CoverUrl,
    DateOnly? DateOfBirth,
    string? CurrentCity,
    string? Hometown,
    string? Workplace,
    string? Education,
    string? Website,
    DateTimeOffset CreatedAt,
    int FollowerCount,
    int FollowingCount,
    bool? IsFollowing,
    bool? IsFollowedBy,
    string? FriendshipState,
    Guid? RequestId = null);
