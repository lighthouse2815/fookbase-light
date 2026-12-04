namespace Fookbase.Api.Modules.Profile.DTOs.Responses;

public sealed record BirthdayFriendResponse(
    Guid UserId,
    string DisplayName,
    string? AvatarUrl,
    BirthdayResponse Birthday);
