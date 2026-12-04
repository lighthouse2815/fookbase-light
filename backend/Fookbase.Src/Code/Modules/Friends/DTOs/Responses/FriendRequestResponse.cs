using Fookbase.Api.Modules.Profile.Projections;

namespace Fookbase.Api.Modules.Friends.DTOs.Responses;

public sealed record FriendRequestResponse(
    Guid Id,
    Guid SenderUserId,
    Guid ReceiverUserId,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? RespondedAtUtc,
    AuthorDisplayIdentity? SenderProfile = null,
    AuthorDisplayIdentity? ReceiverProfile = null);
