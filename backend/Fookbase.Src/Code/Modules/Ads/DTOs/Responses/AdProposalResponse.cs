namespace Fookbase.Api.Modules.Ads.DTOs.Responses;

public sealed record AdProposalResponse(
    Guid Id,
    Guid UserId,
    string SponsorName,
    string AltText,
    Guid MediaId,
    string TargetUrl,
    string Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReviewedAtUtc,
    string? RejectionReason,
    string ContentVersion);

public sealed record AdProposalPageResponse(
    IReadOnlyList<AdProposalResponse> Items,
    int Offset,
    int Limit,
    int Total);
