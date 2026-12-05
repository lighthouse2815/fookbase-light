namespace Fookbase.Api.Modules.Events.DTOs.Responses;

public sealed record EventInvitationSummary(
    Guid Id,
    string Name,
    DateTimeOffset StartsAtUtc,
    string HostName,
    string? CoverUrl,
    string Privacy,
    int GoingCount,
    int InterestedCount);
