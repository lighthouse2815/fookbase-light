namespace Fookbase.Api.Modules.Events.DTOs.Responses;

public sealed record EventInvitationResponse(
    Guid Id,
    Guid EventId,
    Guid InviterUserId,
    Guid InviteeUserId,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? RespondedAtUtc,
    EventInvitationSummary? Event = null,
    string? InviterDisplayName = null,
    string? InviterAvatarUrl = null);
