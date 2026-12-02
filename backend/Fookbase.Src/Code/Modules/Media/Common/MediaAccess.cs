using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Media.Common;

internal static class MediaAccess
{
    internal static ApplicationError? CheckOwner(MediaAsset? asset, Guid ownerUserId)
    {
        if (asset is null)
        {
            return NotFound();
        }

        return asset.OwnerUserId == ownerUserId
            ? null
            : new ApplicationError("media_forbidden", "Only the media owner may access this metadata.",
                ApplicationErrorType.FORBIDDEN);
    }

    internal static ApplicationError NotFound() =>
        new("media_not_found", "The media asset was not found.", ApplicationErrorType.NOT_FOUND);
}
