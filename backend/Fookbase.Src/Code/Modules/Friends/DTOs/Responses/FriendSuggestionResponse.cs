using Fookbase.Api.Modules.Profile.Projections;

namespace Fookbase.Api.Modules.Friends.DTOs.Responses;

public sealed record FriendSuggestionResponse(
    AuthorDisplayIdentity Profile,
    int MutualFriendCount,
    bool IsFollowing);
