using Fookbase.Api.Modules.Ads.DTOs.Requests;
using Fookbase.Api.Modules.Ads.DTOs.Responses;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Ads.Mappers;
using Fookbase.Api.Modules.Ads.Repositories;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Ads.Services;

public sealed class AdBannerService(
    AdBannerRepository adBannerRepository,
    MediaRepository mediaRepository,
    MediaReadService mediaReadService,
    FookbaseUnitOfWork fookbaseUnitOfWork)
{
    public async Task<AdBannerResponse?> GetSidebarAsync(CancellationToken cancellationToken = default)
    {
        var banner = await adBannerRepository.FindSidebarSettingsAsync(cancellationToken);
        if (banner is not { Enabled: true })
        {
            return null;
        }

        var image = await mediaReadService.FindReadUrlAsync(banner.MediaId, cancellationToken);
        return image is null ? null : AdsMapper.ToBannerResponse(banner, image.Url);
    }

    public Task<AdBannerSettingsResponse?> GetSettingsAsync(CancellationToken cancellationToken = default) =>
        adBannerRepository.FindSidebarSettingsAsync(cancellationToken);

    public async Task<AdBannerSettingsResponse> UpdateSidebarAsync(
        Guid actorUserId, UpdateAdBannerRequest request, CancellationToken cancellationToken = default)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var result = await SaveSidebarAsync(actorUserId, actorUserId, request, null, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    internal Task<AdBannerSettingsResponse> PublishProposalAsync(
        Guid actorUserId, AdProposal proposal, CancellationToken cancellationToken) =>
        SaveSidebarAsync(actorUserId, proposal.UserId, new UpdateAdBannerRequest(
            proposal.UserId, proposal.SponsorName, proposal.AltText, proposal.MediaId, proposal.TargetUrl, true),
            proposal.Id, cancellationToken);

    internal async Task<AdBanner?> FindPublishedBannerForUpdateAsync(Guid proposalId, CancellationToken cancellationToken)
    {
        await adBannerRepository.LockSidebarAsync(cancellationToken);
        var banner = await adBannerRepository.FindSidebarForUpdateAsync(cancellationToken);
        return banner is { Enabled: true } && banner.SourceProposalId == proposalId ? banner : null;
    }

    private async Task<AdBannerSettingsResponse> SaveSidebarAsync(Guid actorUserId, Guid mediaOwnerUserId,
        UpdateAdBannerRequest request, Guid? sourceProposalId, CancellationToken cancellationToken)
    {
        await adBannerRepository.LockSidebarAsync(cancellationToken);
        var banner = await adBannerRepository.FindSidebarForUpdateAsync(cancellationToken);

        if (request.UserId is Guid userId && !await adBannerRepository.UserExistsAsync(userId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.INVALID_AD_USER);
        }

        await mediaRepository.LockAssetAsync(request.MediaId, cancellationToken);
        var image = await mediaRepository.FindReadyImageAsync(request.MediaId, cancellationToken);
        if (image is null)
        {
            throw new BusinessException(ErrorCode.INVALID_AD_IMAGE);
        }

        if ((sourceProposalId.HasValue || banner?.MediaId != image.Id) && image.OwnerUserId != mediaOwnerUserId)
        {
            throw new BusinessException(ErrorCode.AD_IMAGE_NOT_OWNED);
        }

        var sponsorName = request.SponsorName.Trim();
        var altText = request.AltText.Trim();
        var targetUrl = request.TargetUrl.Trim();
        var now = DateTimeOffset.UtcNow;
        if (banner is null)
        {
            banner = new AdBanner(Guid.NewGuid(), request.UserId, sponsorName, altText,
                request.MediaId, targetUrl, request.Enabled, actorUserId, now, sourceProposalId);
            await adBannerRepository.InsertAsync(banner, cancellationToken: cancellationToken);
        }
        else
        {
            banner.Update(request.UserId, sponsorName, altText, request.MediaId,
                targetUrl, request.Enabled, actorUserId, now, sourceProposalId);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return AdsMapper.ToSettingsResponse(banner);
    }

}
