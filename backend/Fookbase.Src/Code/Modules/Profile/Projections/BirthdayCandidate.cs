namespace Fookbase.Api.Modules.Profile.Projections;

internal sealed record BirthdayCandidate(
    Guid UserId,
    string DisplayName,
    string AvatarUrl,
    DateOnly DateOfBirth);
