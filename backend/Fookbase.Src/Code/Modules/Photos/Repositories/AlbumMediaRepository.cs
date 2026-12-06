using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Photos.Repositories;

public sealed class AlbumMediaRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, AlbumMedia>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<AlbumMedia?> FindAlbumMediaAsync(Guid albumId, Guid mediaId, CancellationToken cancellationToken) =>
        QueryAlbumMedia(albumId).SingleOrDefaultAsync(albumMedia => albumMedia.MediaId == mediaId, cancellationToken);

    internal Task<AlbumMedia?> FindAlbumMediaForUpdateAsync(Guid albumId, Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.AlbumMedia.SingleOrDefaultAsync(
            albumMedia => albumMedia.AlbumId == albumId && albumMedia.MediaId == mediaId, cancellationToken);

    internal Task<bool> HasAlbumMediaAsync(Guid albumId, Guid mediaId, CancellationToken cancellationToken) =>
        QueryAlbumMedia(albumId).AnyAsync(albumMedia => albumMedia.MediaId == mediaId, cancellationToken);

    internal Task<long?> FindLastAlbumSortOrderAsync(Guid albumId, CancellationToken cancellationToken) =>
        QueryAlbumMedia(albumId).Select(albumMedia => (long?)albumMedia.SortOrder).MaxAsync(cancellationToken);

    internal Task<bool> HasCustomAlbumMediaAsync(Guid mediaId, CancellationToken cancellationToken) =>
        dbContext.AlbumMedia.AnyAsync(albumMedia =>
            albumMedia.MediaId == mediaId && albumMedia.Album.DeletedAtUtc == null &&
            albumMedia.Album.AlbumType == PhotoAlbumType.CUSTOM, cancellationToken);

    internal IQueryable<AlbumMedia> QueryAlbumMedia(Guid albumId) =>
        dbContext.AlbumMedia.AsNoTracking().Where(albumMedia => albumMedia.AlbumId == albumId);
}
