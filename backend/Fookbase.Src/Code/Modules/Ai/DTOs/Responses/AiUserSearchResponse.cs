namespace Fookbase.Api.Modules.Ai.DTOs.Responses;

public sealed record AiUserSearchResponse(Guid UserId, string DisplayName, string? AvatarUrl);
