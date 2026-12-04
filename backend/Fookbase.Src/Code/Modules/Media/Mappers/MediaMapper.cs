using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Shared.Common;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Media.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class MediaMapper
{
    internal static MediaResponse ToMediaResponse(MediaAsset asset) => new(
        asset.Id, asset.OwnerUserId, asset.MediaType.ToString().ToLowerInvariant(), GetStatus(asset).ToApiName(),
        asset.ContentType, asset.SizeBytes, asset.CreatedAtUtc, asset.DeletedAtUtc,
        asset.DurationMs, asset.Width, asset.Height,
        asset.MediaType == MediaType.VIDEO && asset.IsReady);

    internal static MediaStatus GetStatus(MediaAsset asset) => asset switch
    {
        { DeletedAtUtc: not null } => MediaStatus.DELETED,
        { IsReady: true } => MediaStatus.READY,
        { ProcessingFailed: true } => MediaStatus.FAILED,
        _ => MediaStatus.PROCESSING
    };

    internal static partial UploadIntentResponse ToUploadIntentResponse(
        DirectUploadIntent intent, Guid mediaId, string uploadMethod, DateTimeOffset expiresAtUtc, string completionToken);
}
