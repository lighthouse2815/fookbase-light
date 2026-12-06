using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Entities;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Photos.Services;

public sealed class PhotoAccessService(UserBlockService userBlockService, FriendshipRepository friendshipRepository)
{
    public async Task<bool> CanViewAsync(PhotoAlbum photoAlbum, Guid? viewerUserId, CancellationToken cancellationToken = default)
    {
        if (viewerUserId == photoAlbum.OwnerUserId) return true;
        if (viewerUserId is null || await IsBlockedAsync(photoAlbum.OwnerUserId, viewerUserId.Value, cancellationToken)) return false;
        return photoAlbum.Privacy == PhotoAlbumPrivacy.PUBLIC ||
               photoAlbum.Privacy == PhotoAlbumPrivacy.FRIENDS && await AreFriendsAsync(photoAlbum.OwnerUserId, viewerUserId.Value, cancellationToken);
    }

    public Task<bool> IsBlockedAsync(Guid firstUserId, Guid secondUserId, CancellationToken cancellationToken = default) =>
        userBlockService.IsBlockedAsync(firstUserId, secondUserId, cancellationToken);

    private Task<bool> AreFriendsAsync(Guid firstUserId, Guid secondUserId, CancellationToken cancellationToken) =>
        friendshipRepository.AnyAsync(
            UserPair.MatchesFriendship(UserPair.Create(firstUserId, secondUserId)), cancellationToken);
}
