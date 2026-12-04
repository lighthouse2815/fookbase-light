namespace Fookbase.Api.Modules.Profile.Projections;

public sealed record AuthorDisplayIdentity(
    Guid UserId,
    string DisplayName,
    string AvatarUrl);
