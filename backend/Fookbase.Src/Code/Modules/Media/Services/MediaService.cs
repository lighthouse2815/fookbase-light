using System.Security.Cryptography;
using System.Text.Json;
using Fookbase.Api.Modules.Media.Mappers;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Media.Common;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Abstractions;
using Fookbase.Api.Modules.Media.Config;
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
    MediaRepository mediaRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    IObjectStorage objectStorage,
    MediaOptions mediaOptions,
    IDataProtectionProvider dataProtectionProvider,
    IMemoryCache memoryCache)
{
    private readonly IDataProtector uploadProtector = dataProtectionProvider.CreateProtector("Fookbase.Media.Upload.v1");

    public async Task<UploadIntentResponse> CreateUploadAsync(
        Guid ownerUserId,
        CreateUploadRequest request,
        CancellationToken cancellationToken = default)
    {
        var contentType = request.ContentType.Trim().ToLowerInvariant();
        var format = MediaFormat.SupportedFormats[contentType];

        var now = DateTimeOffset.UtcNow;
        var expiresAt = now.AddMinutes(mediaOptions.UploadUrlExpiryMinutes);
        var id = Guid.NewGuid();
        var objectKey = $"{ownerUserId:N}/{id:N}{format.Extension}";
        var receipt = new UploadReceipt(id, ownerUserId, objectKey, format.MediaType,
            contentType, request.SizeBytes, expiresAt);
        var uploadIntent = await objectStorage.CreateDirectUploadIntentAsync(
            objectKey, format.MediaType, TimeSpan.FromMinutes(mediaOptions.UploadUrlExpiryMinutes), cancellationToken);
        return MediaMapper.ToUploadIntentResponse(uploadIntent, id, "POST", expiresAt,
            uploadProtector.Protect(JsonSerializer.Serialize(receipt)));
    }

    public async Task<MediaResponse> CompleteAsync(
        Guid ownerUserId,
        Guid mediaId,
        string? completionToken,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await mediaRepository.LockUploadAsync(mediaId, cancellationToken);
        var existingAsset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
        if (existingAsset is not null)
        {
            EnsureOwner(existingAsset, ownerUserId);
            if (MediaMapper.GetStatus(existingAsset) is not (MediaStatus.READY or MediaStatus.PROCESSING))
            {
                throw new BusinessException(ErrorCode.MEDIA_UPLOAD_CANNOT_COMPLETE);
            }

            return MediaMapper.ToMediaResponse(existingAsset);
        }

        var receipt = ReadUploadReceipt(completionToken);
        if (receipt is null || receipt.MediaId != mediaId || receipt.OwnerUserId != ownerUserId)
        {
            throw new BusinessException(ErrorCode.MEDIA_NOT_FOUND);
        }

        var now = DateTimeOffset.UtcNow;
        if (receipt.ExpiresAtUtc <= now)
        {
            throw new BusinessException(ErrorCode.MEDIA_UPLOAD_EXPIRED);
        }

        var storedObject = await objectStorage.GetInfoAsync(receipt.ObjectKey, receipt.MediaType, cancellationToken);
        if (storedObject is null)
        {
            throw new BusinessException(ErrorCode.MEDIA_UPLOAD_OBJECT_MISSING);
        }

        var maximumSize = receipt.MediaType == MediaType.IMAGE
            ? mediaOptions.MaximumImageSizeBytes
            : mediaOptions.MaximumVideoSizeBytes;
        if (!storedObject.IsAuthenticated ||
            storedObject.SizeBytes != receipt.SizeBytes || storedObject.SizeBytes > maximumSize)
        {
            throw new BusinessException(ErrorCode.MEDIA_UPLOAD_SIZE_MISMATCH);
        }

        var expectedFormat = Path.GetExtension(receipt.ObjectKey).TrimStart('.');
        if (!string.Equals(storedObject.Format, expectedFormat, StringComparison.OrdinalIgnoreCase))
        {
            throw new BusinessException(ErrorCode.MEDIA_UPLOAD_FORMAT_MISMATCH);
        }

        var url = await objectStorage.CreateSignedGetUrlAsync(receipt.ObjectKey, receipt.MediaType, cancellationToken);
        var completedAt = DateTimeOffset.UtcNow;
        var asset = new MediaAsset(mediaId, ownerUserId, receipt.MediaType, receipt.ObjectKey,
            receipt.ContentType, storedObject.SizeBytes, completedAt, url);
        if (storedObject.Video is { } video)
        {
            asset.CompleteVideo(video.VideoUrl, video.PosterUrl, video.DurationMs, video.Width, video.Height);
        }

        await mediaRepository.InsertAsync(asset, cancellationToken: cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return MediaMapper.ToMediaResponse(asset);
    }

    public async Task<MediaResponse> GetMetadataAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = EnsureOwner(await mediaRepository.FindAssetAsync(mediaId, cancellationToken), ownerUserId);

        var cacheKey = $"cloudinary:video:{mediaId:N}";
        if (asset.IsProcessingVideo && !memoryCache.TryGetValue(cacheKey, out _))
        {
            memoryCache.Set(cacheKey, true, TimeSpan.FromSeconds(10));
            var stored = await objectStorage.GetInfoAsync(asset.ObjectKey, MediaType.VIDEO, cancellationToken);
            if (stored?.Video is { } video)
            {
                asset = await SaveVideoResultAsync(asset.Id, asset.ObjectKey, video, failed: false, cancellationToken) ?? asset;
            }
        }

        return MediaMapper.ToMediaResponse(asset);
    }

    internal async Task AcceptCloudVideoNotificationAsync(Guid mediaId, string objectKey,
        CloudVideoRenditions? video, bool failed, CancellationToken cancellationToken)
    {
        var asset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is null)
        {
            // The callback can reach Fookbase before the client confirms the upload.
            throw new BusinessException(ErrorCode.CLOUD_VIDEO_NOTIFICATION_RETRY);
        }

        if (asset.ObjectKey != objectKey || !asset.IsProcessingVideo)
        {
            return;
        }

        if (video is null)
        {
            var stored = await objectStorage.GetInfoAsync(objectKey, MediaType.VIDEO, cancellationToken);
            video = stored?.Video;
        }

        if (video is null && !failed)
        {
            throw new BusinessException(ErrorCode.CLOUD_VIDEO_NOTIFICATION_RETRY);
        }

        if (await SaveVideoResultAsync(mediaId, objectKey, video, failed, cancellationToken) is null)
        {
            throw new BusinessException(ErrorCode.CLOUD_VIDEO_NOTIFICATION_RETRY);
        }
    }

    private async Task<MediaAsset?> SaveVideoResultAsync(Guid mediaId, string objectKey, CloudVideoRenditions? video,
        bool failed, CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await mediaRepository.LockAssetAsync(mediaId, cancellationToken);
        var asset = await mediaRepository.FindAssetForUpdateAsync(mediaId, cancellationToken);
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

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return asset;
    }

    public async Task ValidatePostMediaAsync(
        Guid ownerUserId,
        IReadOnlyCollection<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        foreach (var mediaId in mediaIds)
        {
            var asset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
            if (asset is not { IsReady: true })
            {
                throw new BusinessException(ErrorCode.INVALID_ATTACHMENT_MEDIA);
            }

            if (asset.OwnerUserId != ownerUserId)
            {
                throw new BusinessException(ErrorCode.ATTACHMENT_MEDIA_NOT_OWNED);
            }
        }
    }

    public async Task ValidateReelVideoAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not
            {
                IsReady: true, MediaType: MediaType.VIDEO, PosterUrl: not null,
                DurationMs: not null, Width: not null, Height: not null
            })
        {
            throw new BusinessException(ErrorCode.INVALID_REEL_VIDEO);
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            throw new BusinessException(ErrorCode.REEL_VIDEO_NOT_OWNED);
        }

        if (asset.DurationMs < mediaOptions.MinimumReelDurationMs || asset.DurationMs > mediaOptions.MaximumReelDurationMs)
        {
            throw new BusinessException(ErrorCode.INVALID_REEL_DURATION with
            {
                Message = $"Thời lượng video Reel phải từ {mediaOptions.MinimumReelDurationMs} đến {mediaOptions.MaximumReelDurationMs} mili giây."
            });
        }
    }

    public async Task ValidateStoryMediaAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true })
        {
            throw new BusinessException(ErrorCode.INVALID_STORY_MEDIA);
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            throw new BusinessException(ErrorCode.STORY_MEDIA_NOT_OWNED);
        }

        if (asset.MediaType == MediaType.IMAGE)
        {
            return;
        }

        if (asset is not
            {
                MediaType: MediaType.VIDEO, PosterUrl: not null,
                DurationMs: not null, Width: not null, Height: not null
            })
        {
            throw new BusinessException(ErrorCode.INVALID_STORY_VIDEO);
        }

        if (asset.DurationMs > mediaOptions.MaximumStoryVideoDurationMs)
        {
            throw new BusinessException(ErrorCode.INVALID_STORY_DURATION with
            {
                Message = $"Video đăng tin không được dài quá {mediaOptions.MaximumStoryVideoDurationMs} mili giây."
            });
        }
    }

    public async Task ValidateProfileImageAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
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
        await mediaRepository.LockAssetAsync(mediaId, cancellationToken);
        await ValidateProfileImageAsync(ownerUserId, mediaId, cancellationToken);
    }

    public async Task ValidateEventCoverImageAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await mediaRepository.FindReadyImageAsync(mediaId, cancellationToken);
        if (asset is null || asset.OwnerUserId != ownerUserId)
            throw new BusinessException(ErrorCode.INVALID_EVENT_COVER);
    }

    public async Task ValidateGroupCoverImageAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true })
        {
            throw new BusinessException(ErrorCode.GROUP_COVER_IMAGE_NOT_READY);
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            throw new BusinessException(ErrorCode.GROUP_COVER_IMAGE_NOT_OWNED);
        }

        if (asset.MediaType != MediaType.IMAGE)
        {
            throw new BusinessException(ErrorCode.INVALID_GROUP_COVER_MEDIA_TYPE);
        }
    }

    public async Task ValidatePageImageForUpdateAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        await mediaRepository.LockAssetAsync(mediaId, cancellationToken);
        var asset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true })
        {
            throw new BusinessException(ErrorCode.PAGE_IMAGE_NOT_READY);
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            throw new BusinessException(ErrorCode.PAGE_IMAGE_NOT_OWNED);
        }

        if (asset.MediaType != MediaType.IMAGE)
        {
            throw new BusinessException(ErrorCode.INVALID_PAGE_MEDIA_TYPE);
        }
    }

    public async Task DeleteAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await mediaRepository.LockAssetAsync(mediaId, cancellationToken);
        var asset = EnsureOwner(await mediaRepository.FindAssetForUpdateAsync(mediaId, cancellationToken), ownerUserId);

        if (asset.DeletedAtUtc is not null)
        {
            return;
        }

        if (!asset.IsReady)
        {
            throw new BusinessException(ErrorCode.MEDIA_NOT_READY_TO_DELETE);
        }

        var isReferencedByPost = await mediaRepository.HasPostAttachmentAsync(mediaId, cancellationToken);
        var isReferencedByActiveProfile = await mediaRepository.HasProfileMediaReferenceAsync(mediaId, cancellationToken);
        var isReferencedByActiveGroup = await mediaRepository.HasActiveGroupReferenceAsync(mediaId, cancellationToken);
        var isReferencedByActivePage = await mediaRepository.HasActivePageReferenceAsync(mediaId, cancellationToken);
        var isReferencedByMessage = await mediaRepository.HasMessageAttachmentAsync(mediaId, cancellationToken);
        var isReferencedByConversationPhoto = await mediaRepository.HasConversationPhotoReferenceAsync(mediaId, cancellationToken);
        var isReferencedByStory = await mediaRepository.HasActiveStoryReferenceAsync(mediaId, cancellationToken);
        var isReferencedByEvent = await mediaRepository.HasActiveEventReferenceAsync(mediaId, cancellationToken);
        var isReferencedByAlbum = await mediaRepository.HasAlbumReferenceAsync(mediaId, cancellationToken);
        var isReferencedByAd = await mediaRepository.HasAdMediaReferenceAsync(mediaId, cancellationToken);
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
            throw new BusinessException(ErrorCode.MEDIA_IS_REFERENCED);
        }

        if (!asset.ObjectKey.StartsWith("seed-external/", StringComparison.Ordinal))
        {
            await objectStorage.DeleteAsync(asset.ObjectKey, asset.MediaType, cancellationToken);
        }

        asset.MarkDeleted(DateTimeOffset.UtcNow);
        // Finish recording a confirmed deletion even if the client disconnects.
        await fookbaseUnitOfWork.SaveChangesAsync(CancellationToken.None);
        await transaction.CommitAsync(CancellationToken.None);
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

    private sealed record UploadReceipt(Guid MediaId, Guid OwnerUserId, string ObjectKey, MediaType MediaType,
        string ContentType, long SizeBytes, DateTimeOffset ExpiresAtUtc);
}
