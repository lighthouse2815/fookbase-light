using Fookbase.Api.Modules.Photos.DTOs.Responses;
using Fookbase.Api.Modules.Photos.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Photos.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class AlbumMediaMapper
{
    [MapPropertyFromSource(nameof(AlbumMediaResponse.AccessUrl), Use = nameof(AccessUrl))]
    [MapperIgnoreTarget(nameof(AlbumMediaResponse.PreviewUrl))]
    internal static partial AlbumMediaResponse ToAlbumMediaResponse(AlbumMedia albumMedia);

    internal static partial PhotoDetailResponse ToPhotoDetailResponse(AlbumMedia albumMedia, Guid ownerUserId, string url);

    internal static string AccessPath(Guid albumId, Guid mediaId) => $"/api/albums/{albumId}/media/{mediaId}/access";

    private static string AccessUrl(AlbumMedia albumMedia) => AccessPath(albumMedia.AlbumId, albumMedia.MediaId);
}
