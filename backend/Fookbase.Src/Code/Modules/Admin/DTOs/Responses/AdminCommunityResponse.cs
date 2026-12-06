namespace Fookbase.Api.Modules.Admin.DTOs.Responses;

public sealed record AdminCommunityResponse
{
    public Guid Id { get; init; }
    public required string Name { get; init; }
    public string? Username { get; init; }
    public string? AvatarUrl { get; init; }
    public Guid? OwnerUserId { get; init; }
    public string? OwnerUsername { get; init; }
    public int AudienceCount { get; init; }
    public bool IsPublic { get; init; }
    public DateTimeOffset? ModerationRestrictedAtUtc { get; init; }
}
