using System.Security.Cryptography;
using System.Text.Json;
using Fookbase.Api.Modules.Media.Mappers;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Media.Common;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Abstractions;
using Fookbase.Api.Modules.Media.Config;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Media.DTOs.Requests;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using static Fookbase.Api.Modules.Media.Common.MediaAccess;

namespace Fookbase.Api.Modules.Media.Services;

public sealed class MediaService(
    MediaRepository repository,
    FookbaseUnitOfWork unitOfWork,
    IObjectStorage objectStorage,
    MediaOptions options,
    IDataProtectionProvider protectionProvider,
    IMemoryCache cache,
    TimeProvider timeProvider)
{
    private readonly IDataProtector uploadProtector = protectionProvider.CreateProtector("Fookbase.Media.Upload.v1");

    public async Task<ApplicationResult<UploadIntentResponse>> CreateUploadAsync(
        Guid ownerUserId,
        CreateUploadRequest request,
        CancellationToken cancellationToken = default)
    {
        var contentType = request.ContentType.Trim().ToLowerInvariant();
        var format = MediaFormat.SupportedFormats[contentType];

        var now = timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(options.UploadUrlExpiryMinutes);
        var id = Guid.NewGuid();
        var objectKey = $"{ownerUserId:N}/{id:N}{format.Extension}";
        var receipt = new UploadReceipt(id, ownerUserId, objectKey, format.MediaType,
            contentType, request.SizeBytes, expiresAt);
        var uploadIntent = await objectStorage.CreateDirectUploadIntentAsync(
            objectKey, format.MediaType, TimeSpan.FromMinutes(options.UploadUrlExpiryMinutes), cancellationToken);
        return ApplicationResult<UploadIntentResponse>.Success(
            MediaMapper.ToUploadIntentResponse(uploadIntent, id, "POST", expiresAt,
                uploadProtector.Protect(JsonSerializer.Serialize(receipt))));
    }

    public async Task<ApplicationResult<MediaResponse>> CompleteAsync(
        Guid ownerUserId,
        Guid mediaId,
        string? completionToken,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await repository.LockUploadAsync(mediaId, cancellationToken);
        var existingAsset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (existingAsset is not null)
        {
            var accessError = CheckOwner(existingAsset, ownerUserId);
            if (accessError is not null)
            {
                return ApplicationResult<MediaResponse>.Failure(accessError);
            }

            return MediaMapper.GetStatus(existingAsset) is MediaStatus.READY or MediaStatus.PROCESSING
                ? ApplicationResult<MediaResponse>.Success(MediaMapper.ToMediaResponse(existingAsset))
                : Conflict<MediaResponse>("invalid_media_status", "The upload cannot be completed.");
        }

        var receipt = ReadUploadReceipt(completionToken);
        if (receipt is null || receipt.MediaId != mediaId || receipt.OwnerUserId != ownerUserId)
        {
            return ApplicationResult<MediaResponse>.Failure(NotFound());
        }

        var now = timeProvider.GetUtcNow();
        if (receipt.ExpiresAtUtc <= now)
        {
            return Conflict<MediaResponse>("upload_expired", "The upload intent has expired.");
        }

        var storedObject = await objectStorage.GetInfoAsync(receipt.ObjectKey, receipt.MediaType, cancellationToken);
        if (storedObject is null)
        {
            return Conflict<MediaResponse>("upload_object_missing", "The uploaded object was not found.");
        }

        var maximumSize = receipt.MediaType == MediaType.IMAGE
            ? options.MaximumImageSizeBytes
            : options.MaximumVideoSizeBytes;
        if (!storedObject.IsAuthenticated ||
            storedObject.SizeBytes != receipt.SizeBytes || storedObject.SizeBytes > maximumSize)
        {
            return InvalidUpload("uploaded_size_mismatch", "The uploaded object size does not match the declared size.");
        }

        var expectedFormat = Path.GetExtension(receipt.ObjectKey).TrimStart('.');
        if (!string.Equals(storedObject.Format, expectedFormat, StringComparison.OrdinalIgnoreCase))
        {
            return InvalidUpload("invalid_file_signature", "The uploaded file format does not match its declared content type.");
        }

        var url = await objectStorage.CreateSignedGetUrlAsync(receipt.ObjectKey, receipt.MediaType, cancellationToken);
        var completedAt = timeProvider.GetUtcNow();
        var asset = new MediaAsset(mediaId, ownerUserId, receipt.MediaType, receipt.ObjectKey,
            receipt.ContentType, storedObject.SizeBytes, completedAt, url);
        if (storedObject.Video is { } video)
        {
            asset.CompleteVideo(video.VideoUrl, video.PosterUrl, video.DurationMs, video.Width, video.Height);
        }

        await repository.InsertAsync(asset, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult<MediaResponse>.Success(MediaMapper.ToMediaResponse(asset));
    }

    public async Task<ApplicationResult<MediaResponse>> GetMetadataAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        var accessError = CheckOwner(asset, ownerUserId);
        if (accessError is not null)
        {
            return ApplicationResult<MediaResponse>.Failure(accessError);
        }

        var cacheKey = $"cloudinary:video:{mediaId:N}";
        if (asset!.IsProcessingVideo && !cache.TryGetValue(cacheKey, out _))
        {
            cache.Set(cacheKey, true, TimeSpan.FromSeconds(10));
            var stored = await objectStorage.GetInfoAsync(asset.ObjectKey, MediaType.VIDEO, cancellationToken);
            if (stored?.Video is { } video)
            {
                asset = await SaveVideoResultAsync(asset.Id, asset.ObjectKey, video, failed: false, cancellationToken) ?? asset;
            }
        }

        return ApplicationResult<MediaResponse>.Success(MediaMapper.ToMediaResponse(asset));
    }

    internal async Task<bool> AcceptCloudVideoNotificationAsync(Guid mediaId, string objectKey,
        CloudVideoRenditions? video, bool failed, CancellationToken cancellationToken)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is null)
        {
            // The callback can reach Fookbase before the client confirms the upload.
            return false;
        }

        if (asset.ObjectKey != objectKey || !asset.IsProcessingVideo)
        {
            return true;
        }

        if (video is null)
        {
            var stored = await objectStorage.GetInfoAsync(objectKey, MediaType.VIDEO, cancellationToken);
            video = stored?.Video;
        }

        if (video is null && !failed)
        {
            return false;
        }

        return await SaveVideoResultAsync(mediaId, objectKey, video, failed, cancellationToken) is not null;
    }

    private async Task<MediaAsset?> SaveVideoResultAsync(Guid mediaId, string objectKey, CloudVideoRenditions? video,
        bool failed, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await repository.LockAssetAsync(mediaId, cancellationToken);
        var asset = await repository.FindAssetForUpdateAsync(mediaId, cancellationToken);
        if (asset is not { IsProcessingVideo: true } || asset.ObjectKey != objectKey)
        {
            return asset;
        }

        if (video is not null)
        {
            asset.CompleteVideo(video.VideoUrl, video.PosterUrl, video.DurationMs, video.Width, video.Height);
        }
        else if (failed)
        {
            await objectStorage.DeleteAsync(asset.ObjectKey, asset.MediaType, cancellationToken);
            asset.MarkProcessingFailed();
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return asset;
    }

    public async Task<ApplicationResult> ValidatePostMediaAsync(
        Guid ownerUserId,
        IReadOnlyCollection<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        foreach (var mediaId in mediaIds)
        {
            var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
            if (asset is not { IsReady: true })
            {
                return ApplicationResult.Failure(new ApplicationError(
                    "invalid_media", "Every attachment must be ready.", ApplicationErrorType.CONFLICT));
            }

            if (asset.OwnerUserId != ownerUserId)
            {
                return ApplicationResult.Failure(new ApplicationError(
                    "media_not_owned", "Only the media owner can attach it.", ApplicationErrorType.FORBIDDEN));
            }
        }

        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult> ValidateReelVideoAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not
            {
                IsReady: true, MediaType: MediaType.VIDEO, PosterUrl: not null,
                DurationMs: not null, Width: not null, Height: not null
            })
        {
            return ApplicationResult.Failure(new ApplicationError(
                "invalid_reel_video",
                "The reel video must be fully processed and ready.",
                ApplicationErrorType.CONFLICT));
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            return ApplicationResult.Failure(new ApplicationError(
                "media_not_owned", "Only the media owner can publish this reel video.",
                ApplicationErrorType.FORBIDDEN));
        }

        return asset.DurationMs < options.MinimumReelDurationMs || asset.DurationMs > options.MaximumReelDurationMs
            ? ApplicationResult.Failure(new ApplicationError(
                "invalid_reel_duration",
                $"Reel videos must be between {options.MinimumReelDurationMs} and {options.MaximumReelDurationMs} milliseconds.",
                ApplicationErrorType.VALIDATION))
            : ApplicationResult.Success();
    }

    public async Task<ApplicationResult> ValidateStoryMediaAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true })
        {
            return ApplicationResult.Failure(new ApplicationError(
                "invalid_story_media", "Story media must be ready.", ApplicationErrorType.CONFLICT));
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            return ApplicationResult.Failure(new ApplicationError(
                "media_not_owned", "Only the media owner can publish it as a story.",
                ApplicationErrorType.FORBIDDEN));
        }

        if (asset.MediaType == MediaType.IMAGE)
        {
            return ApplicationResult.Success();
        }

        if (asset is not
            {
                MediaType: MediaType.VIDEO, PosterUrl: not null,
                DurationMs: not null, Width: not null, Height: not null
            })
        {
            return ApplicationResult.Failure(new ApplicationError(
                "invalid_story_video", "Story video must be fully processed and ready.",
                ApplicationErrorType.CONFLICT));
        }

        return asset.DurationMs > options.MaximumStoryVideoDurationMs
            ? ApplicationResult.Failure(new ApplicationError(
                "invalid_story_duration",
                $"Story videos cannot exceed {options.MaximumStoryVideoDurationMs} milliseconds.",
                ApplicationErrorType.VALIDATION))
            : ApplicationResult.Success();
    }

    public async Task ValidateProfileImageAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true })
        {
            throw new BusinessException(ErrorCode.PROFILE_IMAGE_NOT_READY);
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            throw new BusinessException(ErrorCode.PROFILE_IMAGE_NOT_OWNED);
        }

        if (asset.MediaType != MediaType.IMAGE)
        {
            throw new BusinessException(ErrorCode.INVALID_PROFILE_MEDIA_TYPE);
        }
    }

    internal async Task ValidateProfileImageForUpdateAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        await repository.LockAssetAsync(mediaId, cancellationToken);
        await ValidateProfileImageAsync(ownerUserId, mediaId, cancellationToken);
    }

    public async Task ValidateEventCoverImageAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindReadyImageAsync(mediaId, cancellationToken);
        if (asset is null || asset.OwnerUserId != ownerUserId)
            throw new BusinessException(ErrorCode.INVALID_EVENT_COVER);
    }

    public async Task<ApplicationResult> ValidateGroupCoverImageAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true })
        {
            return ApplicationResult.Failure(new ApplicationError(
                "invalid_media", "The group cover image must be ready.", ApplicationErrorType.VALIDATION));
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            return ApplicationResult.Failure(new ApplicationError(
                "media_not_owned", "Only the media owner can use this group cover image.",
                ApplicationErrorType.FORBIDDEN));
        }

        return asset.MediaType == MediaType.IMAGE
            ? ApplicationResult.Success()
            : ApplicationResult.Failure(new ApplicationError(
                "invalid_group_cover_media_type", "Group cover media must be an image.",
                ApplicationErrorType.VALIDATION));
    }

    public async Task<ApplicationResult> ValidatePageImageAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true })
        {
            return ApplicationResult.Failure(new ApplicationError(
                "invalid_media", "The Page image must be ready.", ApplicationErrorType.VALIDATION));
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            return ApplicationResult.Failure(new ApplicationError(
                "media_not_owned", "Only the media owner can use this Page image.", ApplicationErrorType.FORBIDDEN));
        }

        return asset.MediaType == MediaType.IMAGE
            ? ApplicationResult.Success()
            : ApplicationResult.Failure(new ApplicationError(
                "invalid_page_media_type", "Page avatar and cover media must be images.", ApplicationErrorType.VALIDATION));
    }

    public async Task<ApplicationResult> DeleteAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await repository.LockAssetAsync(mediaId, cancellationToken);
        var asset = await repository.FindAssetForUpdateAsync(mediaId, cancellationToken);
        var accessError = CheckOwner(asset, ownerUserId);
        if (accessError is not null)
        {
            return ApplicationResult.Failure(accessError);
        }

        if (asset!.DeletedAtUtc is not null)
        {
            return ApplicationResult.Success();
        }

        if (!asset.IsReady)
        {
            return ApplicationResult.Failure(new ApplicationError(
                "invalid_media_status", "Only ready media can be deleted.", ApplicationErrorType.CONFLICT));
        }

        var isReferencedByPost = await repository.HasPostAttachmentAsync(mediaId, cancellationToken);
        var isReferencedByActiveProfile = await repository.HasProfileMediaReferenceAsync(mediaId, cancellationToken);
        var isReferencedByActiveGroup = await repository.HasActiveGroupReferenceAsync(mediaId, cancellationToken);
        var isReferencedByActivePage = await repository.HasActivePageReferenceAsync(mediaId, cancellationToken);
        var isReferencedByMessage = await repository.HasMessageAttachmentAsync(mediaId, cancellationToken);
        var isReferencedByConversationPhoto = await repository.HasConversationPhotoReferenceAsync(mediaId, cancellationToken);
        var isReferencedByStory = await repository.HasActiveStoryReferenceAsync(mediaId, cancellationToken);
        var isReferencedByEvent = await repository.HasActiveEventReferenceAsync(mediaId, cancellationToken);
        var isReferencedByAlbum = await repository.HasAlbumReferenceAsync(mediaId, cancellationToken);
        var isReferencedByAd = await repository.HasAdMediaReferenceAsync(mediaId, cancellationToken);
        if (isReferencedByPost ||
            isReferencedByActiveProfile ||
            isReferencedByActiveGroup ||
            isReferencedByActivePage ||
            isReferencedByMessage ||
            isReferencedByConversationPhoto ||
            isReferencedByStory ||
            isReferencedByEvent ||
            isReferencedByAlbum ||
            isReferencedByAd)
        {
            return ApplicationResult.Failure(new ApplicationError(
                "media_is_referenced", "Attached media cannot be deleted.", ApplicationErrorType.CONFLICT));
        }

        await objectStorage.DeleteAsync(asset.ObjectKey, asset.MediaType, cancellationToken);
        asset.MarkDeleted(timeProvider.GetUtcNow());
        // Finish recording a confirmed deletion even if the client disconnects.
        await unitOfWork.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);
        return ApplicationResult.Success();
    }

    private UploadReceipt? ReadUploadReceipt(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<UploadReceipt>(uploadProtector.Unprotect(token));
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }

    private static ApplicationResult<T> Conflict<T>(string code, string message) =>
        ApplicationResult<T>.Failure(new ApplicationError(code, message, ApplicationErrorType.CONFLICT));

    private static ApplicationResult<MediaResponse> InvalidUpload(string code, string message) =>
        ApplicationResult<MediaResponse>.Failure(new ApplicationError(code, message, ApplicationErrorType.VALIDATION));

    private sealed record UploadReceipt(Guid MediaId, Guid OwnerUserId, string ObjectKey, MediaType MediaType,
        string ContentType, long SizeBytes, DateTimeOffset ExpiresAtUtc);
}
