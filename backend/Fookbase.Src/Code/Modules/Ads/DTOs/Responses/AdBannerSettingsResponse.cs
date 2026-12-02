namespace Fookbase.Api.Modules.Ads.DTOs.Responses;

public sealed record AdBannerSettingsResponse(
    Guid Id,
    Guid? UserId,
    string SponsorName,
    string AltText,
    Guid MediaId,
    string TargetUrl,
    bool Enabled,
    Guid UpdatedByUserId,
    DateTimeOffset UpdatedAtUtc,
    Guid? SourceProposalId);
