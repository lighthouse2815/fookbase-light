using Fookbase.Api.Modules.Profile.Projections;

namespace Fookbase.Api.Modules.Friends.DTOs.Responses;

public sealed record FriendResponse(
    Guid UserId,
    DateTimeOffset FriendsSinceUtc,
    AuthorDisplayIdentity? Profile = null);
