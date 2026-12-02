using Fookbase.Api.Modules.Photos.Repositories;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Entities;

namespace Fookbase.Api.Modules.Photos.Services;

public sealed class PhotoAccessService(PhotosRepository repository)
{
    public async Task<bool> CanViewAsync(PhotoAlbum album, Guid? viewerId, CancellationToken ct = default)
    {
        if (viewerId == album.OwnerUserId) return true;
        if (viewerId is null || await IsBlockedAsync(album.OwnerUserId, viewerId.Value, ct)) return false;
        return album.Privacy == PhotoAlbumPrivacy.PUBLIC ||
               album.Privacy == PhotoAlbumPrivacy.FRIENDS && await AreFriendsAsync(album.OwnerUserId, viewerId.Value, ct);
    }

    public Task<bool> IsBlockedAsync(Guid firstId, Guid secondId, CancellationToken ct = default) =>
        repository.IsBlockedAsync(firstId, secondId, ct);

    private Task<bool> AreFriendsAsync(Guid firstId, Guid secondId, CancellationToken ct) =>
        repository.AreFriendsAsync(firstId, secondId, ct);
}
