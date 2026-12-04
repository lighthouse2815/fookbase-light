namespace Fookbase.Api.Modules.Friends.Projections;

internal sealed record FollowRow(
    Guid UserId,
    DateTimeOffset FollowedAtUtc,
    string DisplayName,
    string AvatarUrl);
