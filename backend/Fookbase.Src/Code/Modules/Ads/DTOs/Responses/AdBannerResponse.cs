namespace Fookbase.Api.Modules.Ads.DTOs.Responses;

public sealed record AdBannerResponse(
    string SponsorName,
    string AltText,
    string ImageUrl,
    string TargetUrl);
