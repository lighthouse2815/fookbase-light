using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Photos.Common;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.DTOs.Requests;
using Fookbase.Api.Modules.Photos.DTOs.Responses;
using Fookbase.Api.Modules.Photos.Entities;
using Fookbase.Api.Modules.Photos.Mappers;
using Fookbase.Api.Modules.Photos.Repositories;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Photos.Services;

public sealed class AlbumMediaService(
    PhotoAlbumService photoAlbumService,
    AlbumMediaRepository albumMediaRepository,
    MediaRepository mediaRepository,
    UserProfileRepository userProfileRepository,
    MediaReadService mediaReadService)
{
    public async Task<PhotoCursorPageResponse<AlbumMediaResponse>> GetMediaAsync(
        Guid albumId,
        Guid? viewerUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        PhotoPagination.ValidateLimit(limit);
        await photoAlbumService.GetVisibleAlbumAsync(albumId, viewerUserId, cancellationToken);

        var albumMediaQuery = albumMediaRepository.QueryAlbumMedia(albumId);
        if (PhotoPagination.TryDecode(cursor, out var cursorSortOrderTimestamp, out var cursorMediaId))
        {
            albumMediaQuery = albumMediaQuery.Where(albumMedia => albumMedia.SortOrder > cursorSortOrderTimestamp.UtcTicks ||
                albumMedia.SortOrder == cursorSortOrderTimestamp.UtcTicks && albumMedia.MediaId.CompareTo(cursorMediaId) > 0);
        }

        var matchingAlbumMedia = await albumMediaQuery
            .OrderBy(albumMedia => albumMedia.SortOrder)
            .ThenBy(albumMedia => albumMedia.MediaId)
            .Include(albumMedia => albumMedia.Media)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var albumMediaResponses = matchingAlbumMedia.Take(limit)
            .Select(item => AlbumMediaMapper.ToAlbumMediaResponse(item) with
            {
                PreviewUrl = item.Media.IsReady ? item.Media.Url : null
            })
            .ToList();
        var nextCursor = matchingAlbumMedia.Count > limit
            ? PhotoPagination.Encode(new DateTimeOffset(matchingAlbumMedia[limit - 1].SortOrder, TimeSpan.Zero), matchingAlbumMedia[limit - 1].MediaId)
            : null;
        return new(albumMediaResponses, nextCursor);
    }

    public async Task<PhotoDetailResponse> GetPhotoAsync(Guid albumId, Guid mediaId, Guid? viewerUserId, CancellationToken cancellationToken = default)
    {
        var album = await photoAlbumService.GetVisibleAlbumAsync(albumId, viewerUserId, cancellationToken);

        var albumMedia = await albumMediaRepository.FindAlbumMediaAsync(albumId, mediaId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.ALBUM_NOT_FOUND);
        var mediaReadUrl = await mediaReadService.FindReadUrlAsync(mediaId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.ALBUM_NOT_FOUND);

        return AlbumMediaMapper.ToPhotoDetailResponse(albumMedia, album.OwnerUserId, mediaReadUrl.Url);
    }

    public async Task<AlbumMediaResponse> AddMediaAsync(Guid actorUserId, Guid albumId, AddAlbumMediaRequest request, CancellationToken cancellationToken = default)
    {
        var mediaId = request.MediaId;

        var album = await photoAlbumService.GetOwnedAlbumAsync(albumId, actorUserId, cancellationToken);
        if (album.AlbumType != PhotoAlbumType.CUSTOM)
        {
            throw new BusinessException(ErrorCode.SYSTEM_ALBUM_ADD_MEDIA_RESTRICTED);
        }

        var mediaAsset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
        if (mediaAsset is null || mediaAsset.OwnerUserId != actorUserId)
        {
            throw new BusinessException(ErrorCode.ALBUM_MEDIA_NOT_OWNED);
        }

        if (mediaAsset.MediaType != MediaType.IMAGE || mediaAsset.DeletedAtUtc is not null)
        {
            throw new BusinessException(ErrorCode.INVALID_ALBUM_MEDIA);
        }

        if (await albumMediaRepository.HasAlbumMediaAsync(albumId, mediaId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALBUM_MEDIA_EXISTS);
        }

        if (await albumMediaRepository.HasCustomAlbumMediaAsync(mediaId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.CUSTOM_ALBUM_MEMBERSHIP_EXISTS);
        }

        var lastSortOrder = await albumMediaRepository.FindLastAlbumSortOrderAsync(albumId, cancellationToken) ?? -1;
        var albumMedia = new AlbumMedia(albumId, mediaId, lastSortOrder + 1, DateTimeOffset.UtcNow);
        await albumMediaRepository.InsertAsync(albumMedia, autoSave: true, cancellationToken: cancellationToken);
        return AlbumMediaMapper.ToAlbumMediaResponse(albumMedia);
    }

    public async Task<AlbumMediaResponse> UpdateCaptionAsync(
        Guid actorUserId,
        Guid albumId,
        Guid mediaId,
        UpdateAlbumMediaRequest updateAlbumMediaRequest,
        CancellationToken cancellationToken = default)
    {
        var album = await photoAlbumService.GetOwnedAlbumAsync(albumId, actorUserId, cancellationToken);
        var albumMedia = await albumMediaRepository.FindAlbumMediaForUpdateAsync(album.Id, mediaId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.ALBUM_NOT_FOUND);
        albumMedia.UpdateCaption(updateAlbumMediaRequest.Caption);
        await albumMediaRepository.UpdateAsync(albumMedia, autoSave: true, cancellationToken: cancellationToken);
        return AlbumMediaMapper.ToAlbumMediaResponse(albumMedia);
    }

    public async Task RemoveMediaAsync(Guid actorUserId, Guid albumId, Guid mediaId, CancellationToken cancellationToken = default)
    {
        var album = await photoAlbumService.GetOwnedAlbumAsync(albumId, actorUserId, cancellationToken);
        var albumMedia = await albumMediaRepository.FindAlbumMediaForUpdateAsync(album.Id, mediaId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.ALBUM_NOT_FOUND);
        if (await userProfileRepository.AnyAsync(userProfile =>
            userProfile.UserId == actorUserId && (userProfile.AvatarMediaId == mediaId || userProfile.CoverMediaId == mediaId),
            cancellationToken))
        {
            throw new BusinessException(ErrorCode.ACTIVE_PROFILE_MEDIA);
        }

        await albumMediaRepository.DeleteAsync(albumMedia, autoSave: true, cancellationToken: cancellationToken);
    }

    public async Task AddSystemMediaAsync(
        Guid ownerUserId,
        PhotoAlbumType albumType,
        Guid mediaId,
        CancellationToken cancellationToken = default)
    {
        if (albumType == PhotoAlbumType.CUSTOM) throw new ArgumentException("System album type is required.", nameof(albumType));
        var mediaAsset = await mediaRepository.FindAssetAsync(mediaId, cancellationToken);
        if (mediaAsset is null || mediaAsset.OwnerUserId != ownerUserId || mediaAsset.MediaType != MediaType.IMAGE || mediaAsset.DeletedAtUtc is not null) return;
        var album = await photoAlbumService.GetOrCreateSystemAlbumAsync(ownerUserId, albumType, cancellationToken);
        if (await albumMediaRepository.HasAlbumMediaAsync(album.Id, mediaId, cancellationToken)) return;
        var lastSortOrder = await albumMediaRepository.FindLastAlbumSortOrderAsync(album.Id, cancellationToken) ?? -1;
        await albumMediaRepository.InsertAsync(
            new AlbumMedia(album.Id, mediaId, lastSortOrder + 1, DateTimeOffset.UtcNow),
            autoSave: true,
            cancellationToken: cancellationToken);
    }
}
