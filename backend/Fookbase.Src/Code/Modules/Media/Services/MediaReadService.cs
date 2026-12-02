using Fookbase.Api.Modules.Media.Abstractions;
using Fookbase.Api.Modules.Media.Config;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Shared.Common;
using static Fookbase.Api.Modules.Media.Common.MediaAccess;

namespace Fookbase.Api.Modules.Media.Services;

public sealed class MediaReadService(
    MediaRepository repository,
    IObjectStorage objectStorage,
    MediaOptions options,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<MediaReadUrlResponse>> CreateReadUrlAsync(
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is null || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null)
        {
            return ApplicationResult<MediaReadUrlResponse>.Failure(NotFound());
        }

        var expiry = TimeSpan.FromMinutes(options.DownloadUrlExpiryMinutes);
        var objectKey = asset.MediaType == MediaType.VIDEO
            ? asset.ProcessedObjectKey
            : asset.ObjectKey;
        if (string.IsNullOrWhiteSpace(objectKey))
        {
            return ApplicationResult<MediaReadUrlResponse>.Failure(NotFound());
        }

        var url = await objectStorage.CreateSignedGetUrlAsync(objectKey, asset.MediaType, cancellationToken);
        return ApplicationResult<MediaReadUrlResponse>.Success(
            new MediaReadUrlResponse(
                asset.Id,
                url,
                timeProvider.GetUtcNow().Add(expiry),
                asset.MediaType.ToString().ToLowerInvariant(),
                asset.MediaType == MediaType.VIDEO ? "video/mp4" : asset.ContentType));
    }

    public async Task<ApplicationResult<MediaReadUrlResponse>> CreatePosterReadUrlAsync(
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is null || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null ||
            asset.MediaType != MediaType.VIDEO || string.IsNullOrWhiteSpace(asset.PosterObjectKey))
        {
            return ApplicationResult<MediaReadUrlResponse>.Failure(NotFound());
        }

        var expiry = TimeSpan.FromMinutes(options.DownloadUrlExpiryMinutes);
        var url = await objectStorage.CreateSignedGetUrlAsync(
            asset.PosterObjectKey, MediaType.IMAGE, cancellationToken);
        return ApplicationResult<MediaReadUrlResponse>.Success(
            new MediaReadUrlResponse(
                asset.Id,
                url,
                timeProvider.GetUtcNow().Add(expiry),
                "image",
                "image/jpeg"));
    }

    public async Task<ApplicationResult<MediaReadUrlResponse>> CreateOwnerReadUrlAsync(
        Guid ownerUserId,
        Guid mediaId,
        bool poster,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        var accessError = CheckOwner(asset, ownerUserId);
        if (accessError is not null)
        {
            return ApplicationResult<MediaReadUrlResponse>.Failure(accessError);
        }

        return poster
            ? await CreatePosterReadUrlAsync(mediaId, cancellationToken)
            : await CreateReadUrlAsync(mediaId, cancellationToken);
    }
}
