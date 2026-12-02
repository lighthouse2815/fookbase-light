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
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Media.Common.MediaAccess;

namespace Fookbase.Api.Modules.Media.Services;

public sealed class MediaService(
    MediaRepository repository,
    FookbaseUnitOfWork unitOfWork,
    IObjectStorage objectStorage,
    MediaOptions options,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<UploadIntentResponse>> CreateUploadAsync(
        Guid ownerUserId,
        CreateUploadRequest request,
        CancellationToken cancellationToken = default)
    {
        var fileName = Path.GetFileName(request.FileName);
        var contentType = request.ContentType.Trim().ToLowerInvariant();
        var format = MediaFormat.SupportedFormats[contentType];

        var now = timeProvider.GetUtcNow();
        var expiresAt = now.AddMinutes(options.UploadUrlExpiryMinutes);
        var id = Guid.NewGuid();
        var objectKey = $"{ownerUserId:N}/{id:N}{format.Extension}";
        var asset = new MediaAsset(
            id, ownerUserId, format.MediaType, objectKey, fileName, contentType,
            request.SizeBytes, now, expiresAt);
        await repository.InsertAsync(asset, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var uploadIntent = await objectStorage.CreateDirectUploadIntentAsync(
            objectKey, format.MediaType, TimeSpan.FromMinutes(options.UploadUrlExpiryMinutes), cancellationToken);
        return ApplicationResult<UploadIntentResponse>.Success(
            MediaMapper.ToUploadIntentResponse(uploadIntent, id, "POST", expiresAt));
    }

    public async Task<ApplicationResult<MediaResponse>> CompleteAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetForUpdateAsync(mediaId, cancellationToken);
        var accessError = CheckOwner(asset, ownerUserId);
        if (accessError is not null)
        {
            return ApplicationResult<MediaResponse>.Failure(accessError);
        }

        if (asset!.Status == MediaStatus.READY)
        {
            return ApplicationResult<MediaResponse>.Success(MediaMapper.ToMediaResponse(asset));
        }

        if (asset.Status == MediaStatus.PROCESSING)
        {
            return ApplicationResult<MediaResponse>.Success(MediaMapper.ToMediaResponse(asset));
        }

        if (asset.Status != MediaStatus.PENDING_UPLOAD)
        {
            return Conflict<MediaResponse>("invalid_media_status", "The upload cannot be completed.");
        }

        var now = timeProvider.GetUtcNow();
        if (asset.UploadExpiresAtUtc <= now)
        {
            asset.MarkFailed();
            await SaveFailedAsync(asset, cancellationToken);
            return Conflict<MediaResponse>("upload_expired", "The upload intent has expired.");
        }

        var storedObject = await objectStorage.GetInfoAsync(asset.ObjectKey, asset.MediaType, cancellationToken);
        if (storedObject is null)
        {
            return Conflict<MediaResponse>("upload_object_missing", "The uploaded object was not found.");
        }

        var maximumSize = asset.MediaType == MediaType.IMAGE
            ? options.MaximumImageSizeBytes
            : options.MaximumVideoSizeBytes;
        if (storedObject.MediaType != asset.MediaType || !storedObject.IsAuthenticated ||
            storedObject.SizeBytes != asset.DeclaredSizeBytes || storedObject.SizeBytes > maximumSize)
        {
            asset.MarkFailed();
            await SaveFailedAsync(asset, cancellationToken);
            return Failure<MediaResponse>("uploaded_size_mismatch",
                "The uploaded object size does not match the declared size.");
        }

        var prefixLength = checked((int)Math.Min(32L, storedObject.SizeBytes));
        var prefix = await objectStorage.ReadPrefixAsync(asset.ObjectKey, asset.MediaType, prefixLength, cancellationToken);
        var detectedContentType = DetectContentType(prefix);
        if (!string.Equals(detectedContentType, asset.ContentType, StringComparison.OrdinalIgnoreCase))
        {
            asset.MarkFailed();
            await SaveFailedAsync(asset, cancellationToken);
            return Failure<MediaResponse>("invalid_file_signature",
                "The uploaded object signature does not match its declared content type.");
        }

        if (asset.MediaType == MediaType.IMAGE)
        {
            asset.MarkReady(storedObject.SizeBytes, now);
        }
        else
        {
            asset.MarkProcessing(storedObject.SizeBytes, now);
            repository.AddMediaProcessingJob(new MediaProcessingJob(Guid.NewGuid(), asset.Id, now));
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<MediaResponse>.Success(MediaMapper.ToMediaResponse(asset));
    }

    public async Task<ApplicationResult<MediaResponse>> GetMetadataAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        var accessError = CheckOwner(asset, ownerUserId);
        return accessError is null
            ? ApplicationResult<MediaResponse>.Success(MediaMapper.ToMediaResponse(asset!))
            : ApplicationResult<MediaResponse>.Failure(accessError);
    }

    public async Task<ApplicationResult> ValidatePostMediaAsync(
        Guid ownerUserId,
        IReadOnlyCollection<Guid> mediaIds,
        CancellationToken cancellationToken = default)
    {
        foreach (var mediaId in mediaIds)
        {
            var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
            if (asset is null || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null)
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
        if (asset is null || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null ||
            asset.MediaType != MediaType.VIDEO || string.IsNullOrWhiteSpace(asset.ProcessedObjectKey) ||
            string.IsNullOrWhiteSpace(asset.PosterObjectKey) || asset.DurationMs is null ||
            asset.Width is null || asset.Height is null)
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

        return asset.DurationMs < options.MinimumReelDurationMs ||
               asset.DurationMs > options.MaximumReelDurationMs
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
        if (asset is null || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null)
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

        if (asset.MediaType != MediaType.VIDEO ||
            string.IsNullOrWhiteSpace(asset.ProcessedObjectKey) ||
            string.IsNullOrWhiteSpace(asset.PosterObjectKey) ||
            asset.DurationMs is null || asset.Width is null || asset.Height is null)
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
        if (asset is null || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null)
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

    public async Task<ApplicationResult> ValidateGroupCoverImageAsync(
        Guid ownerUserId,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is null || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null)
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
        if (asset is null || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null)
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

        if (asset!.Status == MediaStatus.DELETED)
        {
            return ApplicationResult.Success();
        }

        if (asset.Status != MediaStatus.READY)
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

        var now = timeProvider.GetUtcNow();
        asset.Delete(now);
        repository.AddObjectDeletion(new ObjectDeletion(Guid.NewGuid(), asset.Id, asset.ObjectKey, now));
        if (!string.IsNullOrWhiteSpace(asset.ProcessedObjectKey))
        {
            repository.AddObjectDeletion(new ObjectDeletion(Guid.NewGuid(), asset.Id, asset.ProcessedObjectKey, now));
        }

        if (!string.IsNullOrWhiteSpace(asset.PosterObjectKey))
        {
            repository.AddObjectDeletion(new ObjectDeletion(Guid.NewGuid(), asset.Id, asset.PosterObjectKey, now));
        }
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return ApplicationResult.Success();
    }

    private async Task SaveFailedAsync(MediaAsset asset, CancellationToken cancellationToken)
    {
        repository.AddObjectDeletion(new ObjectDeletion(Guid.NewGuid(),
            asset.Id,
            asset.ObjectKey,
            timeProvider.GetUtcNow()));
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static string? DetectContentType(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xff && bytes[1] == 0xd8 && bytes[2] == 0xff)
            return "image/jpeg";
        if (bytes.Length >= 8 && bytes[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a }))
            return "image/png";
        if (bytes.Length >= 12 && bytes[..4].SequenceEqual("RIFF"u8) && bytes[8..12].SequenceEqual("WEBP"u8))
            return "image/webp";
        if (bytes.Length >= 12 && bytes[4..8].SequenceEqual("ftyp"u8))
            return "video/mp4";
        if (bytes.Length >= 4 && bytes[..4].SequenceEqual(new byte[] { 0x1a, 0x45, 0xdf, 0xa3 }))
            return "video/webm";
        return null;
    }

    private static ApplicationResult<T> Failure<T>(string code, string message) =>
        ApplicationResult<T>.Failure(new ApplicationError(code, message, ApplicationErrorType.VALIDATION));

    private static ApplicationResult<T> Conflict<T>(string code, string message) =>
        ApplicationResult<T>.Failure(new ApplicationError(code, message, ApplicationErrorType.CONFLICT));
}
