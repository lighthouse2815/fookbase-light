using Fookbase.Api.Modules.Ads.Domain.Enums;
using Fookbase.Api.Modules.Ads.DTOs.Responses;
using Fookbase.Api.Modules.Ads.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Ads.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class AdsMapper
{
    internal static partial AdBannerResponse ToBannerResponse(AdBannerSettingsResponse banner, string imageUrl);

    internal static partial AdBannerSettingsResponse ToSettingsResponse(AdBanner banner);

    [MapProperty(nameof(AdProposal.Status), nameof(AdProposalResponse.Status), Use = nameof(MapStatus))]
    internal static partial AdProposalResponse ToProposalResponse(AdProposal proposal);

    private static string MapStatus(AdProposalStatus status) => status.ToString().ToLowerInvariant();
}
