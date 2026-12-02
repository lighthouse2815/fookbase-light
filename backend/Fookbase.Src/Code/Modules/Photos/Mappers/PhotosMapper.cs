using Fookbase.Api.Modules.Photos.DTOs.Responses;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Entities;
using Fookbase.Api.Shared.Common;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Photos.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class PhotosMapper
{
    internal static partial PhotoAlbumResponse ToAlbumResponse(
        PhotoAlbum album, int photoCount, string? previewUrl, bool canManage);

    internal static partial PhotoAlbumSummaryResponse ToAlbumSummaryResponse(PhotoAlbum album, int photoCount, string? previewUrl);

    [MapPropertyFromSource(nameof(AlbumMediaResponse.AccessUrl), Use = nameof(AccessUrl))]
    internal static partial AlbumMediaResponse ToAlbumMediaResponse(AlbumMedia item);

    internal static partial PhotoDetailResponse ToPhotoDetailResponse(AlbumMedia item, Guid ownerUserId, string url);

    internal static string AccessPath(Guid albumId, Guid mediaId) => $"/api/albums/{albumId}/media/{mediaId}/access";

    private static string AccessUrl(AlbumMedia item) => AccessPath(item.AlbumId, item.MediaId);

    private static string MapAlbumType(PhotoAlbumType value) => value.ToApiName().ToLowerInvariant();

    private static string MapPrivacy(PhotoAlbumPrivacy value) => value.ToApiName().ToLowerInvariant();
}
