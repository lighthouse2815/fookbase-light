using Fookbase.Api.Modules.Photos.Mappers;
using Fookbase.Api.Modules.Photos.Repositories;
using Fookbase.Api.Modules.Media.Domain.Enums;
using System.Text;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Photos.DTOs.Requests;
using Fookbase.Api.Modules.Photos.DTOs.Responses;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Entities;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Photos.Services;

public sealed class PhotosService(
    PhotosRepository repository,
    IRepository<AlbumMedia> albumMediaRepository,
    FookbaseUnitOfWork unitOfWork,
    PhotoAccessService access,
    MediaReadService mediaRead,
    TimeProvider time)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 100;

    public async Task<ApplicationResult<PhotoAlbumResponse>> CreateAsync(Guid actorId, CreatePhotoAlbumRequest request, CancellationToken ct = default)
    {
        if (!TryPrivacy(request.Privacy, out var privacy)) return Bad<PhotoAlbumResponse>("invalid_album_privacy", "Album privacy is invalid.");
        var album = new PhotoAlbum(Guid.NewGuid(), actorId, request.Name, request.Description, privacy, time.GetUtcNow());
        await repository.InsertAsync(album, cancellationToken: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ApplicationResult<PhotoAlbumResponse>.Success(await ToAlbumAsync(album, actorId, ct));
    }

    public async Task<ApplicationResult<PhotoAlbumResponse>> GetAsync(Guid albumId, Guid? viewerId, CancellationToken ct = default)
    {
        var album = await Active().SingleOrDefaultAsync(item => item.Id == albumId, ct);
        return album is null || !await access.CanViewAsync(album, viewerId, ct)
            ? NotFound<PhotoAlbumResponse>()
            : ApplicationResult<PhotoAlbumResponse>.Success(await ToAlbumAsync(album, viewerId, ct));
    }

    public async Task<ApplicationResult<PhotoAlbumResponse>> UpdateAsync(Guid actorId, Guid albumId, UpdatePhotoAlbumRequest request, CancellationToken ct = default)
    {
        if (!TryPrivacy(request.Privacy, out var privacy)) return Bad<PhotoAlbumResponse>("invalid_album_privacy", "Album privacy is invalid.");
        var album = await Active().SingleOrDefaultAsync(item => item.Id == albumId && item.OwnerUserId == actorId, ct);
        if (album is null) return NotFound<PhotoAlbumResponse>();
        try { album.UpdateCustom(request.Name, request.Description, privacy, time.GetUtcNow()); await unitOfWork.SaveChangesAsync(ct); return ApplicationResult<PhotoAlbumResponse>.Success(await ToAlbumAsync(album, actorId, ct)); }
        catch (InvalidOperationException exception) { return Bad<PhotoAlbumResponse>("system_album_restricted", exception.Message, ApplicationErrorType.CONFLICT); }
    }

    public async Task<ApplicationResult> DeleteAsync(Guid actorId, Guid albumId, CancellationToken ct = default)
    {
        var album = await Active().SingleOrDefaultAsync(item => item.Id == albumId && item.OwnerUserId == actorId, ct);
        if (album is null) return NotFound();
        try { album.DeleteCustom(time.GetUtcNow()); await unitOfWork.SaveChangesAsync(ct); return ApplicationResult.Success(); }
        catch (InvalidOperationException exception) { return Bad("system_album_restricted", exception.Message, ApplicationErrorType.CONFLICT); }
    }

    public async Task<ApplicationResult<PhotoCursorPageResponse<PhotoAlbumSummaryResponse>>> GetUserAlbumsAsync(Guid ownerId, Guid? viewerId, string? cursor, int limit, CancellationToken ct = default)
    {
        if (!ValidLimit(limit)) return Bad<PhotoCursorPageResponse<PhotoAlbumSummaryResponse>>("invalid_limit", "Limit must be between 1 and 100.");
        if (!await repository.HasUserProfilesAsync(ownerId, ct)) return NotFound<PhotoCursorPageResponse<PhotoAlbumSummaryResponse>>();
        var source = Active().Where(item => item.OwnerUserId == ownerId);
        if (TryDecode(cursor, out var afterAt, out var afterId)) source = source.Where(item => item.CreatedAtUtc < afterAt || item.CreatedAtUtc == afterAt && item.Id.CompareTo(afterId) < 0);
        var all = await source.OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.Id).Take(limit * 3 + 1).ToListAsync(ct);
        var allowed = new List<PhotoAlbum>();
        foreach (var album in all) if (await access.CanViewAsync(album, viewerId, ct)) allowed.Add(album);
        var page = allowed.Take(limit).ToList();
        var albumIds = page.Select(album => album.Id).ToList();
        var summaries = await repository.QuerySummaries(albumIds)
            .Select(album => new
            {
                album.Id,
                Count = album.MediaItems.Count,
                PreviewId = album.MediaItems.OrderBy(item => item.SortOrder).ThenBy(item => item.MediaId)
                    .Select(item => (Guid?)item.MediaId).FirstOrDefault()
            }).ToDictionaryAsync(item => item.Id, ct);
        var items = page.Select(album => ToSummary(album, summaries[album.Id].Count, summaries[album.Id].PreviewId)).ToList();
        return ApplicationResult<PhotoCursorPageResponse<PhotoAlbumSummaryResponse>>.Success(new(items, allowed.Count > limit ? Encode(page[^1].CreatedAtUtc, page[^1].Id) : null));
    }

    public async Task<ApplicationResult<PhotoCursorPageResponse<AlbumMediaResponse>>> GetMediaAsync(Guid albumId, Guid? viewerId, string? cursor, int limit, CancellationToken ct = default)
    {
        if (!ValidLimit(limit)) return Bad<PhotoCursorPageResponse<AlbumMediaResponse>>("invalid_limit", "Limit must be between 1 and 100.");
        var album = await Active().SingleOrDefaultAsync(item => item.Id == albumId, ct);
        if (album is null || !await access.CanViewAsync(album, viewerId, ct)) return NotFound<PhotoCursorPageResponse<AlbumMediaResponse>>();
        var query = repository.QueryAlbumMedia(albumId);
        if (TryDecode(cursor, out var sortAfter, out var mediaAfter)) query = query.Where(item => item.SortOrder > sortAfter.UtcTicks || item.SortOrder == sortAfter.UtcTicks && item.MediaId.CompareTo(mediaAfter) > 0);
        var rows = await query.Take(limit + 1).ToListAsync(ct);
        var visible = rows.Take(limit).Select(PhotosMapper.ToAlbumMediaResponse).ToList();
        return ApplicationResult<PhotoCursorPageResponse<AlbumMediaResponse>>.Success(new(visible, rows.Count > limit ? Encode(new DateTimeOffset(rows[limit - 1].SortOrder, TimeSpan.Zero), rows[limit - 1].MediaId) : null));
    }

    public async Task<ApplicationResult<PhotoDetailResponse>> GetPhotoAsync(Guid albumId, Guid mediaId, Guid? viewerId, CancellationToken ct = default)
    {
        var album = await Active().SingleOrDefaultAsync(item => item.Id == albumId, ct);
        if (album is null || !await access.CanViewAsync(album, viewerId, ct)) return NotFound<PhotoDetailResponse>();
        var row = await repository.FindAlbumMediaAsync(albumId, mediaId, ct);
        if (row is null) return NotFound<PhotoDetailResponse>();
        var url = await mediaRead.CreateReadUrlAsync(mediaId, ct);
        return !url.Succeeded ? NotFound<PhotoDetailResponse>() : ApplicationResult<PhotoDetailResponse>.Success(PhotosMapper.ToPhotoDetailResponse(row, album.OwnerUserId, url.Value!.Url));
    }

    public async Task<ApplicationResult<AlbumMediaResponse>> AddMediaAsync(Guid actorId, Guid albumId, Guid mediaId, CancellationToken ct = default)
    {
        var album = await Active().SingleOrDefaultAsync(item => item.Id == albumId && item.OwnerUserId == actorId, ct);
        if (album is null) return NotFound<AlbumMediaResponse>();
        if (album.AlbumType != PhotoAlbumType.CUSTOM) return Bad<AlbumMediaResponse>("system_album_restricted", "Photos cannot be added directly to a system album.", ApplicationErrorType.CONFLICT);
        var asset = await repository.FindAssetAsync(mediaId, ct);
        if (asset is null || asset.OwnerUserId != actorId) return Bad<AlbumMediaResponse>("media_not_owned", "Only your image can be added to an album.", ApplicationErrorType.FORBIDDEN);
        if (asset.MediaType != MediaType.IMAGE || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null) return Bad<AlbumMediaResponse>("invalid_media", "Only ready images can be added to an album.", ApplicationErrorType.CONFLICT);
        if (await repository.HasAlbumMediaAsync(albumId, mediaId, ct)) return Bad<AlbumMediaResponse>("album_media_exists", "This image is already in the album.", ApplicationErrorType.CONFLICT);
        var anotherCustom = await repository.HasCustomAlbumMediaAsync(mediaId, ct);
        if (anotherCustom) return Bad<AlbumMediaResponse>("custom_album_membership_exists", "An image can belong to only one custom album.", ApplicationErrorType.CONFLICT);
        var max = await repository.FindLastAlbumSortOrderAsync(albumId, ct) ?? -1;
        var row = new AlbumMedia(albumId, mediaId, max + 1, time.GetUtcNow());
        await albumMediaRepository.InsertAsync(row, cancellationToken: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ApplicationResult<AlbumMediaResponse>.Success(PhotosMapper.ToAlbumMediaResponse(row));
    }

    public async Task<ApplicationResult<AlbumMediaResponse>> UpdateCaptionAsync(Guid actorId, Guid albumId, Guid mediaId, UpdateAlbumMediaRequest request, CancellationToken ct = default)
    {
        var album = await Active().SingleOrDefaultAsync(item => item.Id == albumId && item.OwnerUserId == actorId, ct);
        if (album is null) return NotFound<AlbumMediaResponse>();
        var row = await repository.FindAlbumMediaForUpdateAsync(albumId, mediaId, ct);
        if (row is null) return NotFound<AlbumMediaResponse>();
        row.UpdateCaption(request.Caption);
        await unitOfWork.SaveChangesAsync(ct);
        return ApplicationResult<AlbumMediaResponse>.Success(PhotosMapper.ToAlbumMediaResponse(row));
    }

    public async Task<ApplicationResult> RemoveMediaAsync(Guid actorId, Guid albumId, Guid mediaId, CancellationToken ct = default)
    {
        var album = await Active().SingleOrDefaultAsync(item => item.Id == albumId && item.OwnerUserId == actorId, ct);
        if (album is null) return NotFound();
        var row = await repository.FindAlbumMediaForUpdateAsync(albumId, mediaId, ct);
        if (row is null) return NotFound();
        var active = await repository.IsActiveProfileMediaAsync(actorId, mediaId, ct);
        if (active) return Bad("active_profile_media", "Change the active avatar or cover before removing it from album history.", ApplicationErrorType.CONFLICT);
        await albumMediaRepository.DeleteAsync(row, cancellationToken: ct);
        await unitOfWork.SaveChangesAsync(ct);
        return ApplicationResult.Success();
    }

    public async Task AddSystemMediaAsync(Guid ownerId, PhotoAlbumType type, Guid mediaId, CancellationToken ct = default)
    {
        if (type == PhotoAlbumType.CUSTOM) throw new ArgumentException("System album type is required.", nameof(type));
        var asset = await repository.FindAssetAsync(mediaId, ct);
        if (asset is null || asset.OwnerUserId != ownerId || asset.MediaType != MediaType.IMAGE || asset.Status != MediaStatus.READY || asset.DeletedAtUtc is not null) return;
        var album = await GetOrCreateSystemAlbumAsync(ownerId, type, ct);
        if (await repository.HasAlbumMediaAsync(album.Id, mediaId, ct)) return;
        var max = await repository.FindLastAlbumSortOrderAsync(album.Id, ct) ?? -1;
        await albumMediaRepository.InsertAsync(
            new AlbumMedia(album.Id, mediaId, max + 1, time.GetUtcNow()), cancellationToken: ct);
        await unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<PhotoAlbum> GetOrCreateSystemAlbumAsync(Guid ownerId, PhotoAlbumType type, CancellationToken ct)
    {
        var album = await Active().SingleOrDefaultAsync(item => item.OwnerUserId == ownerId && item.AlbumType == type, ct);
        if (album is not null) return album;
        album = new PhotoAlbum(Guid.NewGuid(), ownerId, type, time.GetUtcNow());
        await repository.InsertAsync(album, cancellationToken: ct);
        try { await unitOfWork.SaveChangesAsync(ct); return album; }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_PhotoAlbums_OwnerUserId_AlbumType"
        })
        {
            unitOfWork.ClearTracking();
            return await Active().SingleAsync(item => item.OwnerUserId == ownerId && item.AlbumType == type, ct);
        }
    }

    private IQueryable<PhotoAlbum> Active() => repository.QueryActiveAlbums();
    private async Task<PhotoAlbumResponse> ToAlbumAsync(PhotoAlbum album, Guid? viewerId, CancellationToken ct)
    {
        var rows = repository.QueryAlbumMedia(album.Id);
        var count = await rows.CountAsync(ct);
        var preview = await rows.OrderBy(item => item.SortOrder).ThenBy(item => item.MediaId)
            .Select(item => (Guid?)item.MediaId).FirstOrDefaultAsync(ct);
        return PhotosMapper.ToAlbumResponse(album, count, PreviewUrl(album.Id, preview),
            viewerId == album.OwnerUserId && album.AlbumType == PhotoAlbumType.CUSTOM);
    }

    private static PhotoAlbumSummaryResponse ToSummary(PhotoAlbum album, int count, Guid? preview) =>
        PhotosMapper.ToAlbumSummaryResponse(album, count, PreviewUrl(album.Id, preview));

    private static string? PreviewUrl(Guid albumId, Guid? mediaId) =>
        mediaId is null ? null : PhotosMapper.AccessPath(albumId, mediaId.Value);
    private static bool TryPrivacy(string? value, out PhotoAlbumPrivacy privacy) => EnumText.TryParse(value, true, out privacy) && Enum.IsDefined(privacy);
    private static bool ValidLimit(int value) => value is >= 1 and <= MaximumPageSize;
    private static string Encode(DateTimeOffset value, Guid id) => Convert.ToBase64String(Encoding.UTF8.GetBytes($"{value.UtcTicks}|{id}"));
    private static bool TryDecode(string? value, out DateTimeOffset at, out Guid id)
    {
        at = default;
        id = default;
        try
        {
            var parts = Encoding.UTF8.GetString(Convert.FromBase64String(value ?? string.Empty)).Split('|');
            if (parts.Length != 2 || !long.TryParse(parts[0], out var ticks) || !Guid.TryParse(parts[1], out id)) return false;
            at = new DateTimeOffset(ticks, TimeSpan.Zero);
            return true;
        }
        catch (FormatException) { return false; }
        catch (ArgumentException) { return false; }
    }
    private static ApplicationResult<T> Bad<T>(string code, string message, ApplicationErrorType type = ApplicationErrorType.VALIDATION) => ApplicationResult<T>.Failure(new(code, message, type));
    private static ApplicationResult Bad(string code = "album_not_found", string message = "The album was not found.", ApplicationErrorType type = ApplicationErrorType.NOT_FOUND) => ApplicationResult.Failure(new(code, message, type));
    private static ApplicationResult<T> NotFound<T>() => Bad<T>("album_not_found", "The album was not found.", ApplicationErrorType.NOT_FOUND);
    private static ApplicationResult NotFound() => Bad();
}
