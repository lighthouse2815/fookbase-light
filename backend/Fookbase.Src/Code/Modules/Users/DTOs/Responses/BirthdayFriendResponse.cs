namespace Fookbase.Api.Modules.Users.DTOs.Responses;

public sealed record BirthdayFriendResponse(
    Guid UserId,
    string DisplayName,
    string? AvatarUrl,
    BirthdayResponse Birthday);
