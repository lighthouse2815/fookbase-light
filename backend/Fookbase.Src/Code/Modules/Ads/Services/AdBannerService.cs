using Fookbase.Api.Modules.Ads.DTOs.Requests;
using Fookbase.Api.Modules.Ads.DTOs.Responses;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Ads.Mappers;
using Fookbase.Api.Modules.Ads.Repositories;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Ads.Services;

public sealed class AdBannerService(
    AdBannerRepository repository,
    MediaRepository mediaRepository,
    MediaReadService mediaRead,
    FookbaseUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<AdBannerResponse?> GetSidebarAsync(CancellationToken cancellationToken = default)
    {
        var banner = await repository.FindSidebarSettingsAsync(cancellationToken);
        if (banner is not { Enabled: true })
        {
            return null;
        }

        var image = await mediaRead.CreateReadUrlAsync(banner.MediaId, cancellationToken);
        return image.Value is { } media
            ? AdsMapper.ToBannerResponse(banner, media.Url)
            : null;
    }

    public Task<AdBannerSettingsResponse?> GetSettingsAsync(CancellationToken cancellationToken = default) =>
        repository.FindSidebarSettingsAsync(cancellationToken);

    public async Task<ApplicationResult<AdBannerSettingsResponse>> UpdateSidebarAsync(
        Guid actorUserId, UpdateAdBannerRequest request, CancellationToken cancellationToken = default)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var result = await SaveSidebarAsync(actorUserId, actorUserId, request, null, cancellationToken);
        if (result.Succeeded)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    internal Task<ApplicationResult<AdBannerSettingsResponse>> PublishProposalAsync(
        Guid actorUserId, AdProposal proposal, CancellationToken cancellationToken) =>
        SaveSidebarAsync(actorUserId, proposal.UserId, new UpdateAdBannerRequest(
            proposal.UserId, proposal.SponsorName, proposal.AltText, proposal.MediaId, proposal.TargetUrl, true),
            proposal.Id, cancellationToken);

    internal async Task<AdBanner?> FindPublishedBannerForUpdateAsync(Guid proposalId, CancellationToken cancellationToken)
    {
        await repository.LockSidebarAsync(cancellationToken);
        var banner = await repository.FindSidebarForUpdateAsync(cancellationToken);
        return banner is { Enabled: true } && banner.SourceProposalId == proposalId ? banner : null;
    }

    private async Task<ApplicationResult<AdBannerSettingsResponse>> SaveSidebarAsync(Guid actorUserId, Guid mediaOwnerUserId,
        UpdateAdBannerRequest request, Guid? sourceProposalId, CancellationToken cancellationToken)
    {
        await repository.LockSidebarAsync(cancellationToken);
        var banner = await repository.FindSidebarForUpdateAsync(cancellationToken);

        if (request.UserId is Guid userId && !await repository.UserExistsAsync(userId, cancellationToken))
        {
            return ValidationFailure("invalid_ad_user", "The user associated with the banner does not exist.");
        }

        await mediaRepository.LockAssetAsync(request.MediaId, cancellationToken);
        var image = await mediaRepository.FindReadyImageAsync(request.MediaId, cancellationToken);
        if (image is null)
        {
            return ValidationFailure("invalid_ad_image", "The banner media must be a ready image.");
        }

        if ((sourceProposalId.HasValue || banner?.MediaId != image.Id) && image.OwnerUserId != mediaOwnerUserId)
        {
            return ApplicationResult<AdBannerSettingsResponse>.Failure(new ApplicationError(
                "media_not_owned", "Only the media owner can attach this image.", ApplicationErrorType.FORBIDDEN));
        }

        var sponsorName = request.SponsorName.Trim();
        var altText = request.AltText.Trim();
        var targetUrl = request.TargetUrl.Trim();
        var now = timeProvider.GetUtcNow();
        if (banner is null)
        {
            banner = new AdBanner(Guid.NewGuid(), request.UserId, sponsorName, altText,
                request.MediaId, targetUrl, request.Enabled, actorUserId, now, sourceProposalId);
            await repository.InsertAsync(banner, cancellationToken: cancellationToken);
        }
        else
        {
            banner.Update(request.UserId, sponsorName, altText, request.MediaId,
                targetUrl, request.Enabled, actorUserId, now, sourceProposalId);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<AdBannerSettingsResponse>.Success(AdsMapper.ToSettingsResponse(banner));
    }

    private static ApplicationResult<AdBannerSettingsResponse> ValidationFailure(string code, string message) =>
        ApplicationResult<AdBannerSettingsResponse>.Failure(new ApplicationError(
            code, message, ApplicationErrorType.VALIDATION));
}
