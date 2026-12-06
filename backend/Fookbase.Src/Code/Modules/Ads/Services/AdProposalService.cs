using Fookbase.Api.Modules.Ads.Domain.Enums;
using Fookbase.Api.Modules.Ads.DTOs.Requests;
using Fookbase.Api.Modules.Ads.DTOs.Responses;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Ads.Mappers;
using Fookbase.Api.Modules.Ads.Repositories;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Ads.Services;

public sealed class AdProposalService(
    AdProposalRepository adProposalRepository,
    MediaRepository mediaRepository,
    MediaReadService mediaReadService,
    AdBannerService adBannerService,
    FookbaseUnitOfWork fookbaseUnitOfWork)
{
    public Task<AdProposalPageResponse> ListMineAsync(Guid userId, AdProposalPageRequest page,
        CancellationToken cancellationToken) => ListAsync(userId, null, page, cancellationToken);

    public Task<AdProposalPageResponse> ListForReviewAsync(AdProposalStatus? status, AdProposalPageRequest page,
        CancellationToken cancellationToken) => ListAsync(null, status, page, cancellationToken);

    public async Task<AdProposalResponse> SubmitAsync(Guid userId, CreateAdProposalRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await ValidateImageAsync(request.MediaId, userId, cancellationToken);

        var proposal = new AdProposal(Guid.NewGuid(), userId, request.SponsorName.Trim(), request.AltText.Trim(),
            request.MediaId, request.TargetUrl.Trim(), DateTimeOffset.UtcNow);
        await adProposalRepository.InsertAsync(proposal, cancellationToken: cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return AdsMapper.ToProposalResponse(proposal);
    }

    public async Task<AdProposalResponse> UpdateAsync(Guid id, Guid userId,
        CreateAdProposalRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var proposal = await adProposalRepository.FindForUpdateAsync(id, cancellationToken);
        if (proposal is null || proposal.UserId != userId)
        {
            throw new BusinessException(ErrorCode.AD_PROPOSAL_NOT_FOUND);
        }

        var sponsorName = request.SponsorName.Trim();
        var altText = request.AltText.Trim();
        var targetUrl = request.TargetUrl.Trim();
        if (proposal.SponsorName == sponsorName && proposal.AltText == altText &&
            proposal.MediaId == request.MediaId && proposal.TargetUrl == targetUrl)
        {
            return AdsMapper.ToProposalResponse(proposal);
        }

        if (proposal.Status != AdProposalStatus.APPROVED)
        {
            throw new BusinessException(ErrorCode.AD_PROPOSAL_EDIT_REQUIRES_APPROVAL);
        }

        // Keep the same proposal, sidebar, then media lock order as publishing.
        var banner = await adBannerService.FindPublishedBannerForUpdateAsync(id, cancellationToken);
        await ValidateImageAsync(request.MediaId, userId, cancellationToken);

        proposal.Resubmit(sponsorName, altText, request.MediaId, targetUrl);
        banner?.Disable(userId, DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return AdsMapper.ToProposalResponse(proposal);
    }

    public async Task<MediaReadUrlResponse> GetPreviewAsync(Guid id,
        CancellationToken cancellationToken, string? contentVersion = null)
    {
        var proposal = await adProposalRepository.FindReadOnlyAsync(id, cancellationToken);
        if (proposal is null) throw new BusinessException(ErrorCode.AD_PROPOSAL_NOT_FOUND);
        if (!MatchesContentVersion(proposal, contentVersion))
        {
            throw new BusinessException(ErrorCode.AD_PROPOSAL_CONTENT_CHANGED);
        }

        return await mediaReadService.FindReadUrlAsync(proposal.MediaId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.AD_IMAGE_NOT_FOUND);
    }

    public Task<AdProposalResponse> ApproveAsync(Guid id, Guid reviewerId,
        CancellationToken cancellationToken, string? contentVersion = null) =>
        ReviewAsync(id, reviewerId, null, contentVersion, cancellationToken);

    public Task<AdProposalResponse> RejectAsync(Guid id, Guid reviewerId, RejectAdProposalRequest request,
        CancellationToken cancellationToken, string? contentVersion = null) =>
        ReviewAsync(id, reviewerId, request.Reason.Trim(), contentVersion, cancellationToken);

    public async Task<AdBannerSettingsResponse> PublishAsync(Guid id, Guid reviewerId,
        CancellationToken cancellationToken, string? contentVersion = null)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var proposal = await adProposalRepository.FindForUpdateAsync(id, cancellationToken);
        if (proposal is null) throw new BusinessException(ErrorCode.AD_PROPOSAL_NOT_FOUND);
        if (!MatchesContentVersion(proposal, contentVersion))
        {
            throw new BusinessException(ErrorCode.AD_PROPOSAL_CONTENT_CHANGED);
        }

        if (proposal.Status != AdProposalStatus.APPROVED)
        {
            throw new BusinessException(ErrorCode.AD_PROPOSAL_NOT_APPROVED);
        }

        var result = await adBannerService.PublishProposalAsync(reviewerId, proposal, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return result;
    }

    private async Task<AdProposalPageResponse> ListAsync(Guid? userId, AdProposalStatus? status, AdProposalPageRequest page,
        CancellationToken cancellationToken)
    {
        var (items, total) = await adProposalRepository.ListAsync(userId, status, page.Offset, page.Limit, cancellationToken);
        return new AdProposalPageResponse(items.Select(AdsMapper.ToProposalResponse).ToArray(), page.Offset, page.Limit, total);
    }

    private async Task<AdProposalResponse> ReviewAsync(Guid id, Guid reviewerId, string? rejectionReason,
        string? contentVersion, CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var proposal = await adProposalRepository.FindForUpdateAsync(id, cancellationToken);
        if (proposal is null) throw new BusinessException(ErrorCode.AD_PROPOSAL_NOT_FOUND);
        if (!MatchesContentVersion(proposal, contentVersion))
        {
            throw new BusinessException(ErrorCode.AD_PROPOSAL_CONTENT_CHANGED);
        }

        if (proposal.Status != AdProposalStatus.PENDING) throw new BusinessException(ErrorCode.AD_PROPOSAL_REVIEWED);

        proposal.Review(reviewerId, DateTimeOffset.UtcNow, rejectionReason);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return AdsMapper.ToProposalResponse(proposal);
    }

    private async Task ValidateImageAsync(Guid mediaId, Guid userId, CancellationToken cancellationToken)
    {
        await mediaRepository.LockAssetAsync(mediaId, cancellationToken);
        var image = await mediaRepository.FindReadyImageAsync(mediaId, cancellationToken);
        if (image is null)
        {
            throw new BusinessException(ErrorCode.INVALID_AD_IMAGE);
        }

        if (image.OwnerUserId != userId)
        {
            throw new BusinessException(ErrorCode.AD_IMAGE_NOT_OWNED);
        }
    }

    private static bool MatchesContentVersion(AdProposal proposal, string? contentVersion) =>
        contentVersion is null || proposal.ContentVersion == contentVersion;
}
