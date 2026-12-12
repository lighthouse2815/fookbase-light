using Fookbase.Api.Modules.Media.Config;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using static Fookbase.Api.Modules.Media.Common.MediaAccess;

namespace Fookbase.Api.Modules.Media.Services;

public sealed class MediaReadService(
    MediaRepository mediaRepository,
    MediaOptions mediaOptions)
{
    public async Task<MediaReadUrlResponse?> FindReadUrlAsync(
        Guid mediaId,
        CancellationToken cancellationToken = default) =>
        BuildReadUrl(await mediaRepository.FindAssetAsync(mediaId, cancellationToken), poster: false);

    public async Task<MediaReadUrlResponse?> FindPosterReadUrlAsync(
        Guid mediaId,
        CancellationToken cancellationToken = default) =>
        BuildReadUrl(await mediaRepository.FindAssetAsync(mediaId, cancellationToken), poster: true);

    public async Task<MediaReadUrlResponse> CreateOwnerReadUrlAsync(
        Guid ownerUserId,
        Guid mediaId,
        bool poster,
        CancellationToken cancellationToken = default)
    {
        var asset = EnsureOwner(await mediaRepository.FindAssetAsync(mediaId, cancellationToken), ownerUserId);
        return BuildReadUrl(asset, poster) ?? throw new BusinessException(ErrorCode.MEDIA_NOT_FOUND);
    }

    internal MediaReadUrlResponse? BuildReadUrl(MediaAsset? asset, bool poster)
    {
        if (asset is not { IsReady: true })
        {
            return null;
        }

        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(mediaOptions.DownloadUrlExpiryMinutes);
        if (poster)
        {
            return asset is { MediaType: MediaType.VIDEO, PosterUrl: { } posterUrl }
                ? new MediaReadUrlResponse(asset.Id, posterUrl, expiresAt, "image", "image/jpeg")
                : null;
        }

        return new MediaReadUrlResponse(asset.Id, asset.Url, expiresAt,
            asset.MediaType.ToString().ToLowerInvariant(),
            asset.MediaType == MediaType.VIDEO ? "video/mp4" : asset.ContentType);
    }
}
