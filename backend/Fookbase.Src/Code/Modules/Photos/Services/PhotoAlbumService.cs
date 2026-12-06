using Fookbase.Api.Modules.Photos.Common;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.DTOs.Requests;
using Fookbase.Api.Modules.Photos.DTOs.Responses;
using Fookbase.Api.Modules.Photos.Entities;
using Fookbase.Api.Modules.Photos.Mappers;
using Fookbase.Api.Modules.Photos.Repositories;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Photos.Services;

public sealed class PhotoAlbumService(
    PhotoAlbumRepository photoAlbumRepository,
    AlbumMediaRepository albumMediaRepository,
    UserProfileRepository userProfileRepository,
    FookbaseUnitOfWork unitOfWork,
    PhotoAccessService photoAccessService)
{
    public async Task<PhotoAlbumResponse> CreateAsync(
        Guid actorUserId,
        CreatePhotoAlbumRequest createPhotoAlbumRequest,
        CancellationToken cancellationToken = default)
    {
        var albumPrivacy = ParsePrivacy(createPhotoAlbumRequest.Privacy);
        var album = new PhotoAlbum(
            Guid.NewGuid(), actorUserId, createPhotoAlbumRequest.Name, createPhotoAlbumRequest.Description,
            albumPrivacy, DateTimeOffset.UtcNow);
        await photoAlbumRepository.InsertAsync(album, autoSave: true, cancellationToken: cancellationToken);
        return await ToAlbumAsync(album, actorUserId, cancellationToken);
    }

    public async Task<PhotoAlbumResponse> GetAsync(Guid albumId, Guid? viewerUserId, CancellationToken cancellationToken = default)
    {
        var album = await GetVisibleAlbumAsync(albumId, viewerUserId, cancellationToken);
        return await ToAlbumAsync(album, viewerUserId, cancellationToken);
    }

    public async Task<PhotoAlbumResponse> UpdateAsync(
        Guid actorUserId,
        Guid albumId,
        UpdatePhotoAlbumRequest updatePhotoAlbumRequest,
        CancellationToken cancellationToken = default)
    {
        var albumPrivacy = ParsePrivacy(updatePhotoAlbumRequest.Privacy);
        var album = await GetOwnedAlbumAsync(albumId, actorUserId, cancellationToken);
        try
        {
            album.UpdateCustom(
                updatePhotoAlbumRequest.Name, updatePhotoAlbumRequest.Description, albumPrivacy, DateTimeOffset.UtcNow);
            await photoAlbumRepository.UpdateAsync(album, autoSave: true, cancellationToken: cancellationToken);
            return await ToAlbumAsync(album, actorUserId, cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            throw new BusinessException(ErrorCode.SYSTEM_ALBUM_RESTRICTED with { Message = exception.Message });
        }
    }

    public async Task DeleteAsync(Guid actorUserId, Guid albumId, CancellationToken cancellationToken = default)
    {
        var album = await GetOwnedAlbumAsync(albumId, actorUserId, cancellationToken);
        try
        {
            album.DeleteCustom(DateTimeOffset.UtcNow);
            await photoAlbumRepository.UpdateAsync(album, autoSave: true, cancellationToken: cancellationToken);
        }
        catch (InvalidOperationException exception)
        {
            throw new BusinessException(ErrorCode.SYSTEM_ALBUM_RESTRICTED with { Message = exception.Message });
        }
    }

    public async Task<PhotoCursorPageResponse<PhotoAlbumSummaryResponse>> GetUserAlbumsAsync(
        Guid ownerUserId,
        Guid? viewerUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default)
    {
        PhotoPagination.ValidateLimit(limit);
        if (!await userProfileRepository.AnyAsync(userProfile => userProfile.UserId == ownerUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALBUM_NOT_FOUND);
        }

        var albumsQuery = Active().Where(album => album.OwnerUserId == ownerUserId);
        if (PhotoPagination.TryDecode(cursor, out var cursorCreatedAtUtc, out var cursorAlbumId))
        {
            albumsQuery = albumsQuery.Where(album => album.CreatedAtUtc < cursorCreatedAtUtc ||
                album.CreatedAtUtc == cursorCreatedAtUtc && album.Id.CompareTo(cursorAlbumId) < 0);
        }

        var matchingAlbums = await albumsQuery.OrderByDescending(album => album.CreatedAtUtc)
            .ThenByDescending(album => album.Id).Take(limit * 3 + 1).ToListAsync(cancellationToken);
        var visibleAlbums = new List<PhotoAlbum>();
        foreach (var album in matchingAlbums)
        {
            if (await photoAccessService.CanViewAsync(album, viewerUserId, cancellationToken))
            {
                visibleAlbums.Add(album);
            }
        }

        var pageAlbums = visibleAlbums.Take(limit).ToList();
        var albumIds = pageAlbums.Select(album => album.Id).ToList();
        var summaryByAlbumId = await photoAlbumRepository.QuerySummaries(albumIds)
            .Select(album => new
            {
                album.Id,
                PhotoCount = album.MediaItems.Count,
                PreviewMediaId = album.MediaItems.OrderBy(albumMedia => albumMedia.SortOrder)
                    .ThenBy(albumMedia => albumMedia.MediaId).Select(albumMedia => (Guid?)albumMedia.MediaId).FirstOrDefault()
            }).ToDictionaryAsync(albumSummary => albumSummary.Id, cancellationToken);
        var albumSummaries = pageAlbums.Select(album => ToSummary(
            album, summaryByAlbumId[album.Id].PhotoCount, summaryByAlbumId[album.Id].PreviewMediaId)).ToList();
        return new(albumSummaries, visibleAlbums.Count > limit ? PhotoPagination.Encode(pageAlbums[^1].CreatedAtUtc, pageAlbums[^1].Id) : null);
    }

    internal async Task<PhotoAlbum> GetVisibleAlbumAsync(Guid albumId, Guid? viewerUserId, CancellationToken cancellationToken)
    {
        var album = await Active().SingleOrDefaultAsync(photoAlbum => photoAlbum.Id == albumId, cancellationToken);
        if (album is null || !await photoAccessService.CanViewAsync(album, viewerUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.ALBUM_NOT_FOUND);
        }

        return album;
    }

    internal async Task<PhotoAlbum> GetOwnedAlbumAsync(Guid albumId, Guid ownerUserId, CancellationToken cancellationToken) =>
        await Active().SingleOrDefaultAsync(
            photoAlbum => photoAlbum.Id == albumId && photoAlbum.OwnerUserId == ownerUserId, cancellationToken)
        ?? throw new BusinessException(ErrorCode.ALBUM_NOT_FOUND);

    internal async Task<PhotoAlbum> GetOrCreateSystemAlbumAsync(Guid ownerUserId, PhotoAlbumType albumType, CancellationToken cancellationToken)
    {
        var album = await Active().SingleOrDefaultAsync(
            photoAlbum => photoAlbum.OwnerUserId == ownerUserId && photoAlbum.AlbumType == albumType, cancellationToken);
        if (album is not null) return album;
        album = new PhotoAlbum(Guid.NewGuid(), ownerUserId, albumType, DateTimeOffset.UtcNow);
        try
        {
            return await photoAlbumRepository.InsertAsync(album, autoSave: true, cancellationToken: cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_PhotoAlbums_OwnerUserId_AlbumType"
        })
        {
            unitOfWork.ClearTracking();
            return await Active().SingleAsync(
                photoAlbum => photoAlbum.OwnerUserId == ownerUserId && photoAlbum.AlbumType == albumType, cancellationToken);
        }
    }

    private IQueryable<PhotoAlbum> Active() => photoAlbumRepository.QueryActiveAlbums();
    private async Task<PhotoAlbumResponse> ToAlbumAsync(PhotoAlbum album, Guid? viewerUserId, CancellationToken cancellationToken)
    {
        var albumMediaQuery = albumMediaRepository.QueryAlbumMedia(album.Id);
        var photoCount = await albumMediaQuery.CountAsync(cancellationToken);
        var previewMediaId = await albumMediaQuery.OrderBy(albumMedia => albumMedia.SortOrder).ThenBy(albumMedia => albumMedia.MediaId)
            .Select(albumMedia => (Guid?)albumMedia.MediaId).FirstOrDefaultAsync(cancellationToken);
        return PhotoAlbumMapper.ToAlbumResponse(album, photoCount, PreviewUrl(album.Id, previewMediaId),
            viewerUserId == album.OwnerUserId && album.AlbumType == PhotoAlbumType.CUSTOM);
    }

    private static PhotoAlbumSummaryResponse ToSummary(PhotoAlbum album, int photoCount, Guid? previewMediaId) =>
        PhotoAlbumMapper.ToAlbumSummaryResponse(album, photoCount, PreviewUrl(album.Id, previewMediaId));

    private static string? PreviewUrl(Guid albumId, Guid? previewMediaId) =>
        previewMediaId is null ? null : AlbumMediaMapper.AccessPath(albumId, previewMediaId.Value);

    private static PhotoAlbumPrivacy ParsePrivacy(string? privacyValue)
    {
        if (!EnumText.TryParse<PhotoAlbumPrivacy>(privacyValue, true, out var albumPrivacy) || !Enum.IsDefined(albumPrivacy))
        {
            throw new BusinessException(ErrorCode.INVALID_ALBUM_PRIVACY);
        }

        return albumPrivacy;
    }
}
