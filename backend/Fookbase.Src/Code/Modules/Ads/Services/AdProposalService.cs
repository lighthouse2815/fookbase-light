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
using Microsoft.EntityFrameworkCore;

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

    public Task<AdProposalPageResponse> ListMineAsync(Guid userId, AdProposalPageRequest page,
        CancellationToken cancellationToken) => ListAsync(userId, null, page, cancellationToken);

    public Task<AdProposalPageResponse> ListForReviewAsync(AdProposalStatus? status, AdProposalPageRequest page,
        CancellationToken cancellationToken) => ListAsync(null, status, page, cancellationToken);

    public async Task<ApplicationResult<AdProposalResponse>> SubmitAsync(Guid userId, CreateAdProposalRequest request,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await mediaRepository.LockAssetAsync(request.MediaId, cancellationToken);
        var image = await mediaRepository.FindReadyImageAsync(request.MediaId, cancellationToken);
        if (image is null)
        {
            return ApplicationResult<AdProposalResponse>.Failure(new ApplicationError(
                "invalid_ad_image", "Ảnh banner phải được tải lên hoàn tất.", ApplicationErrorType.VALIDATION));
        }

        if (image.OwnerUserId != userId)
        {
            return ApplicationResult<AdProposalResponse>.Failure(new ApplicationError(
                "media_not_owned", "Bạn chỉ có thể sử dụng ảnh mình đã tải lên.", ApplicationErrorType.FORBIDDEN));
        }

        var proposal = new AdProposal(Guid.NewGuid(), userId, request.SponsorName.Trim(), request.AltText.Trim(),
            image.Id, request.TargetUrl.Trim(), timeProvider.GetUtcNow());
        await repository.InsertAsync(proposal, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult<AdProposalResponse>.Success(AdsMapper.ToProposalResponse(proposal));
    }

    public async Task<ApplicationResult<MediaReadUrlResponse>> GetPreviewAsync(Guid id, CancellationToken cancellationToken)
    {
        var proposal = await repository.FindReadOnlyAsync(id, cancellationToken);
        return proposal is null
            ? ApplicationResult<MediaReadUrlResponse>.Failure(NotFound)
            : await mediaRead.CreateReadUrlAsync(proposal.MediaId, cancellationToken);
    }

    public Task<ApplicationResult<AdProposalResponse>> ApproveAsync(Guid id, Guid reviewerId,
        CancellationToken cancellationToken) => ReviewAsync(id, reviewerId, null, cancellationToken);

    public Task<ApplicationResult<AdProposalResponse>> RejectAsync(Guid id, Guid reviewerId, RejectAdProposalRequest request,
        CancellationToken cancellationToken) => ReviewAsync(id, reviewerId, request.Reason.Trim(), cancellationToken);

    public async Task<ApplicationResult<AdBannerSettingsResponse>> PublishAsync(Guid id, Guid reviewerId,
        CancellationToken cancellationToken)
    {
        var proposal = await repository.FindReadOnlyAsync(id, cancellationToken);
        if (proposal is null) return ApplicationResult<AdBannerSettingsResponse>.Failure(NotFound);
        if (proposal.Status != AdProposalStatus.APPROVED)
        {
            return ApplicationResult<AdBannerSettingsResponse>.Failure(new ApplicationError(
                "ad_proposal_not_approved", "Hãy duyệt đề xuất trước khi đưa lên bảng tin.", ApplicationErrorType.CONFLICT));
        }

        return await banners.PublishProposalAsync(reviewerId, proposal, cancellationToken);
    }

    private async Task<AdProposalPageResponse> ListAsync(Guid? userId, AdProposalStatus? status, AdProposalPageRequest page,
        CancellationToken cancellationToken)
    {
        var (items, total) = await repository.ListAsync(userId, status, page.Offset, page.Limit, cancellationToken);
        return new AdProposalPageResponse(items.Select(AdsMapper.ToProposalResponse).ToArray(), page.Offset, page.Limit, total);
    }

    private async Task<ApplicationResult<AdProposalResponse>> ReviewAsync(Guid id, Guid reviewerId, string? rejectionReason,
        CancellationToken cancellationToken)
    {
        var proposal = await repository.FindForReviewAsync(id, cancellationToken);
        if (proposal is null) return ApplicationResult<AdProposalResponse>.Failure(NotFound);
        if (proposal.Status != AdProposalStatus.PENDING) return ApplicationResult<AdProposalResponse>.Failure(AlreadyReviewed);

        proposal.Review(reviewerId, timeProvider.GetUtcNow(), rejectionReason);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ApplicationResult<AdProposalResponse>.Failure(AlreadyReviewed);
        }

        return ApplicationResult<AdProposalResponse>.Success(AdsMapper.ToProposalResponse(proposal));
    }
}
