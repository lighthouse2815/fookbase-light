using Fookbase.Api.Modules.Media.Config;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Shared.Common;
using static Fookbase.Api.Modules.Media.Common.MediaAccess;

namespace Fookbase.Api.Modules.Media.Services;

public sealed class MediaReadService(
    MediaRepository repository,
    MediaOptions options,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<MediaReadUrlResponse>> CreateReadUrlAsync(
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true })
        {
            return ApplicationResult<MediaReadUrlResponse>.Failure(NotFound());
        }

        var expiry = TimeSpan.FromMinutes(options.DownloadUrlExpiryMinutes);
        return ApplicationResult<MediaReadUrlResponse>.Success(
            new MediaReadUrlResponse(
                asset.Id,
                asset.Url,
                timeProvider.GetUtcNow().Add(expiry),
                asset.MediaType.ToString().ToLowerInvariant(),
                asset.MediaType == MediaType.VIDEO ? "video/mp4" : asset.ContentType));
    }

    public async Task<ApplicationResult<MediaReadUrlResponse>> CreatePosterReadUrlAsync(
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        var asset = await repository.FindAssetAsync(mediaId, cancellationToken);
        if (asset is not { IsReady: true, MediaType: MediaType.VIDEO, PosterUrl: { } url })
        {
            return ApplicationResult<MediaReadUrlResponse>.Failure(NotFound());
        }

        var expiry = TimeSpan.FromMinutes(options.DownloadUrlExpiryMinutes);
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
