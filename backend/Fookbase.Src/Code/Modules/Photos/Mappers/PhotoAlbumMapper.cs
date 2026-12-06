using Fookbase.Api.Modules.Photos.DTOs.Responses;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Entities;
using Fookbase.Api.Shared.Common;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Photos.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class PhotoAlbumMapper
{
    internal static partial PhotoAlbumResponse ToAlbumResponse(
        PhotoAlbum album, int photoCount, string? previewUrl, bool canManage);

    internal static partial PhotoAlbumSummaryResponse ToAlbumSummaryResponse(PhotoAlbum album, int photoCount, string? previewUrl);

    private static string MapAlbumType(PhotoAlbumType albumType) => albumType.ToApiName().ToLowerInvariant();

    private static string MapPrivacy(PhotoAlbumPrivacy albumPrivacy) => albumPrivacy.ToApiName().ToLowerInvariant();
}
