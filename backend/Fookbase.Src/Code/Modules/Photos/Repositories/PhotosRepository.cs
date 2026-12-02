using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Photos.Repositories;

public sealed class PhotosRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, PhotoAlbum>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<bool> IsBlockedAsync(Guid firstId, Guid secondId, CancellationToken ct) =>
        dbContext.BlockedUsers.AsNoTracking().AnyAsync(item =>
            (item.BlockerUserId == firstId && item.BlockedAccountId == secondId) ||
            (item.BlockerUserId == secondId && item.BlockedAccountId == firstId), ct);

    internal Task<bool> AreFriendsAsync(Guid firstId, Guid secondId, CancellationToken ct) =>
        dbContext.Friendships.AsNoTracking().AnyAsync(item =>
            (item.User1Id == firstId && item.User2Id == secondId) ||
            (item.User1Id == secondId && item.User2Id == firstId), ct);

    internal Task<bool> HasUserProfilesAsync(Guid ownerId, CancellationToken ct) =>
        dbContext.UserProfiles.AsNoTracking().AnyAsync(item => item.UserId == ownerId, ct);

    internal IQueryable<PhotoAlbum> QuerySummaries(List<Guid> albumIds) =>
        dbContext.PhotoAlbums.AsNoTracking().Where(album => albumIds.Contains(album.Id));

    internal Task<AlbumMedia?> FindAlbumMediaAsync(Guid albumId, Guid mediaId, CancellationToken ct) =>
        dbContext.AlbumMedia.AsNoTracking().SingleOrDefaultAsync(item => item.AlbumId == albumId && item.MediaId == mediaId, ct);

    internal Task<MediaAsset?> FindAssetAsync(Guid mediaId, CancellationToken ct) =>
        dbContext.MediaAssets.AsNoTracking().SingleOrDefaultAsync(item => item.Id == mediaId, ct);

    internal Task<bool> HasAlbumMediaAsync(Guid albumId, Guid mediaId, CancellationToken ct) =>
        dbContext.AlbumMedia.AnyAsync(item => item.AlbumId == albumId && item.MediaId == mediaId, ct);

    internal Task<long?> FindLastAlbumSortOrderAsync(Guid albumId, CancellationToken ct) =>
        dbContext.AlbumMedia.Where(item => item.AlbumId == albumId).Select(item => (long?)item.SortOrder).MaxAsync(ct);

    internal Task<AlbumMedia?> FindAlbumMediaForUpdateAsync(Guid albumId, Guid mediaId, CancellationToken ct) =>
        dbContext.AlbumMedia.SingleOrDefaultAsync(item => item.AlbumId == albumId && item.MediaId == mediaId, ct);

    internal Task<bool> IsActiveProfileMediaAsync(Guid actorId, Guid mediaId, CancellationToken ct) =>
        dbContext.UserProfiles.AsNoTracking().AnyAsync(item => item.UserId == actorId && (item.AvatarMediaId == mediaId || item.CoverMediaId == mediaId), ct);

    internal IQueryable<PhotoAlbum> QueryActiveAlbums() =>
        dbContext.PhotoAlbums.Where(item => item.DeletedAtUtc == null);

    internal Task<bool> HasCustomAlbumMediaAsync(Guid mediaId, CancellationToken ct) =>
        (from item in dbContext.AlbumMedia
         join album in QueryActiveAlbums() on item.AlbumId equals album.Id
         where item.MediaId == mediaId && album.AlbumType == PhotoAlbumType.CUSTOM
         select item).AnyAsync(ct);

    internal IQueryable<AlbumMedia> QueryAlbumMedia(Guid albumId) =>
        dbContext.AlbumMedia.AsNoTracking().Where(item => item.AlbumId == albumId);
}
