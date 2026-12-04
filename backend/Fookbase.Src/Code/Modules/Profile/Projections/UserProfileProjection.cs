namespace Fookbase.Api.Modules.Profile.Projections;

internal sealed class UserProfileProjection
{
    public Guid UserId { get; init; }

    public bool IsBlocked { get; init; }

    public bool IsActive { get; init; }

    public string DisplayName { get; init; } = null!;

    public string? Bio { get; init; }

    public required string AvatarUrl { get; init; }

    public required string CoverUrl { get; init; }

    public DateOnly? DateOfBirth { get; init; }

    public string? CurrentCity { get; init; }

    public string? Hometown { get; init; }

    public string? Workplace { get; init; }

    public string? Education { get; init; }

    public string? Website { get; init; }

    public DateTimeOffset CreatedAt { get; init; }

    public int FollowerCount { get; init; }

    public int FollowingCount { get; init; }

    public bool? IsFollowing { get; init; }

    public bool? IsFollowedBy { get; init; }

    public string? FriendshipState { get; init; }

    public Guid? RequestId { get; init; }
}
