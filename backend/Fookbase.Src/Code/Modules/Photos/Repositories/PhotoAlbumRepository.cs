using Fookbase.Api.Modules.Photos.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Photos.Repositories;

public sealed class PhotoAlbumRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, PhotoAlbum>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal IQueryable<PhotoAlbum> QuerySummaries(List<Guid> albumIds) =>
        dbContext.PhotoAlbums.AsNoTracking().Where(album => albumIds.Contains(album.Id));

    internal IQueryable<PhotoAlbum> QueryActiveAlbums() =>
        dbContext.PhotoAlbums.Where(album => album.DeletedAtUtc == null);
}
