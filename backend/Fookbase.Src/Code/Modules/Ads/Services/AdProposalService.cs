using Fookbase.Api.Modules.Ads.Domain.Enums;
using Fookbase.Api.Modules.Ads.DTOs.Requests;
using Fookbase.Api.Modules.Ads.DTOs.Responses;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Ads.Mappers;
using Fookbase.Api.Modules.Ads.Repositories;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Ads.Services;

public sealed class AdProposalService(
    AdProposalRepository repository,
    MediaRepository mediaRepository,
    MediaReadService mediaRead,
    AdBannerService banners,
    FookbaseUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    private static readonly ApplicationError NotFound = new(
        "ad_proposal_not_found", "Không tìm thấy đề xuất quảng cáo.", ApplicationErrorType.NOT_FOUND);
    private static readonly ApplicationError AlreadyReviewed = new(
        "ad_proposal_reviewed", "Đề xuất này đã được xét duyệt.", ApplicationErrorType.CONFLICT);
    private static readonly ApplicationError EditRequiresApproval = new(
        "ad_proposal_edit_requires_approval", "Chỉ có thể chỉnh sửa đề xuất đã được duyệt.", ApplicationErrorType.CONFLICT);
    private static readonly ApplicationError ContentChanged = new(
        "ad_proposal_content_changed", "Đề xuất đã thay đổi. Hãy tải lại danh sách để xem nội dung mới.", ApplicationErrorType.CONFLICT);

    public Task<AdProposalPageResponse> ListMineAsync(Guid userId, AdProposalPageRequest page,
        CancellationToken cancellationToken) => ListAsync(userId, null, page, cancellationToken);

    public Task<AdProposalPageResponse> ListForReviewAsync(AdProposalStatus? status, AdProposalPageRequest page,
        CancellationToken cancellationToken) => ListAsync(null, status, page, cancellationToken);

    public async Task<ApplicationResult<AdProposalResponse>> SubmitAsync(Guid userId, CreateAdProposalRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var imageError = await ValidateImageAsync(request.MediaId, userId, cancellationToken);
        if (imageError is not null)
        {
            return ApplicationResult<AdProposalResponse>.Failure(imageError);
        }

        var proposal = new AdProposal(Guid.NewGuid(), userId, request.SponsorName.Trim(), request.AltText.Trim(),
            request.MediaId, request.TargetUrl.Trim(), timeProvider.GetUtcNow());
        await repository.InsertAsync(proposal, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult<AdProposalResponse>.Success(AdsMapper.ToProposalResponse(proposal));
    }

    public async Task<ApplicationResult<AdProposalResponse>> UpdateAsync(Guid id, Guid userId,
        CreateAdProposalRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var proposal = await repository.FindForUpdateAsync(id, cancellationToken);
        if (proposal is null || proposal.UserId != userId)
        {
            return ApplicationResult<AdProposalResponse>.Failure(NotFound);
        }

        var sponsorName = request.SponsorName.Trim();
        var altText = request.AltText.Trim();
        var targetUrl = request.TargetUrl.Trim();
        if (proposal.SponsorName == sponsorName && proposal.AltText == altText &&
            proposal.MediaId == request.MediaId && proposal.TargetUrl == targetUrl)
        {
            return ApplicationResult<AdProposalResponse>.Success(AdsMapper.ToProposalResponse(proposal));
        }

        if (proposal.Status != AdProposalStatus.APPROVED)
        {
            return ApplicationResult<AdProposalResponse>.Failure(EditRequiresApproval);
        }

        // Keep the same proposal, sidebar, then media lock order as publishing.
        var banner = await banners.FindPublishedBannerForUpdateAsync(id, cancellationToken);
        var imageError = await ValidateImageAsync(request.MediaId, userId, cancellationToken);
        if (imageError is not null)
        {
            return ApplicationResult<AdProposalResponse>.Failure(imageError);
        }

        proposal.Resubmit(sponsorName, altText, request.MediaId, targetUrl);
        banner?.Disable(userId, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult<AdProposalResponse>.Success(AdsMapper.ToProposalResponse(proposal));
    }

    public async Task<ApplicationResult<MediaReadUrlResponse>> GetPreviewAsync(Guid id,
        CancellationToken cancellationToken, string? contentVersion = null)
    {
        var proposal = await repository.FindReadOnlyAsync(id, cancellationToken);
        if (proposal is null) return ApplicationResult<MediaReadUrlResponse>.Failure(NotFound);
        if (!MatchesContentVersion(proposal, contentVersion))
        {
            return ApplicationResult<MediaReadUrlResponse>.Failure(ContentChanged);
        }

        return await mediaRead.CreateReadUrlAsync(proposal.MediaId, cancellationToken);
    }

    public Task<ApplicationResult<AdProposalResponse>> ApproveAsync(Guid id, Guid reviewerId,
        CancellationToken cancellationToken, string? contentVersion = null) =>
        ReviewAsync(id, reviewerId, null, contentVersion, cancellationToken);

    public Task<ApplicationResult<AdProposalResponse>> RejectAsync(Guid id, Guid reviewerId, RejectAdProposalRequest request,
        CancellationToken cancellationToken, string? contentVersion = null) =>
        ReviewAsync(id, reviewerId, request.Reason.Trim(), contentVersion, cancellationToken);

    public async Task<ApplicationResult<AdBannerSettingsResponse>> PublishAsync(Guid id, Guid reviewerId,
        CancellationToken cancellationToken, string? contentVersion = null)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var proposal = await repository.FindForUpdateAsync(id, cancellationToken);
        if (proposal is null) return ApplicationResult<AdBannerSettingsResponse>.Failure(NotFound);
        if (!MatchesContentVersion(proposal, contentVersion))
        {
            return ApplicationResult<AdBannerSettingsResponse>.Failure(ContentChanged);
        }

        if (proposal.Status != AdProposalStatus.APPROVED)
        {
            return ApplicationResult<AdBannerSettingsResponse>.Failure(new ApplicationError(
                "ad_proposal_not_approved", "Hãy duyệt đề xuất trước khi đưa lên bảng tin.", ApplicationErrorType.CONFLICT));
        }

        var result = await banners.PublishProposalAsync(reviewerId, proposal, cancellationToken);
        if (result.Succeeded)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    private async Task<AdProposalPageResponse> ListAsync(Guid? userId, AdProposalStatus? status, AdProposalPageRequest page,
        CancellationToken cancellationToken)
    {
        var (items, total) = await repository.ListAsync(userId, status, page.Offset, page.Limit, cancellationToken);
        return new AdProposalPageResponse(items.Select(AdsMapper.ToProposalResponse).ToArray(), page.Offset, page.Limit, total);
    }

    private async Task<ApplicationResult<AdProposalResponse>> ReviewAsync(Guid id, Guid reviewerId, string? rejectionReason,
        string? contentVersion, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var proposal = await repository.FindForUpdateAsync(id, cancellationToken);
        if (proposal is null) return ApplicationResult<AdProposalResponse>.Failure(NotFound);
        if (!MatchesContentVersion(proposal, contentVersion))
        {
            return ApplicationResult<AdProposalResponse>.Failure(ContentChanged);
        }

        if (proposal.Status != AdProposalStatus.PENDING) return ApplicationResult<AdProposalResponse>.Failure(AlreadyReviewed);

        proposal.Review(reviewerId, timeProvider.GetUtcNow(), rejectionReason);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult<AdProposalResponse>.Success(AdsMapper.ToProposalResponse(proposal));
    }

    private async Task<ApplicationError?> ValidateImageAsync(Guid mediaId, Guid userId, CancellationToken cancellationToken)
    {
        await mediaRepository.LockAssetAsync(mediaId, cancellationToken);
        var image = await mediaRepository.FindReadyImageAsync(mediaId, cancellationToken);
        if (image is null)
        {
            return new ApplicationError(
                "invalid_ad_image", "Ảnh banner phải được tải lên hoàn tất.", ApplicationErrorType.VALIDATION);
        }

        if (image.OwnerUserId != userId)
        {
            return new ApplicationError(
                "media_not_owned", "Bạn chỉ có thể sử dụng ảnh mình đã tải lên.", ApplicationErrorType.FORBIDDEN);
        }

        return null;
    }

    private static bool MatchesContentVersion(AdProposal proposal, string? contentVersion) =>
        contentVersion is null || proposal.ContentVersion == contentVersion;
}
