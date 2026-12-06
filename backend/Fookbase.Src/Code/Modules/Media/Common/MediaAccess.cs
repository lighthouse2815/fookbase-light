using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Media.Common;

internal static class MediaAccess
{
    internal static MediaAsset EnsureOwner(MediaAsset? asset, Guid ownerUserId)
    {
        if (asset is null)
        {
            throw new BusinessException(ErrorCode.MEDIA_NOT_FOUND);
        }

        if (asset.OwnerUserId != ownerUserId)
        {
            throw new BusinessException(ErrorCode.MEDIA_FORBIDDEN);
        }

        return asset;
    }
}
