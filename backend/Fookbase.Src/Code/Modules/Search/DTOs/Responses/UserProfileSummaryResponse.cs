namespace Fookbase.Api.Modules.Search.DTOs.Responses;

public sealed record UserProfileSummaryResponse(
    Guid UserId,
    string DisplayName,
    string AvatarUrl,
    bool IsFollowing,
    string FriendshipState);
