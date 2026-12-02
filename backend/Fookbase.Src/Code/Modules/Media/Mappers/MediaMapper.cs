using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Shared.Common;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Media.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class MediaMapper
{
    [MapProperty(nameof(MediaAsset.OriginalFileName), nameof(MediaResponse.FileName))]
    [MapPropertyFromSource(nameof(MediaResponse.HasProcessedVideo), Use = nameof(HasProcessedVideo))]
    internal static partial MediaResponse ToMediaResponse(MediaAsset asset);

    internal static partial UploadIntentResponse ToUploadIntentResponse(
        DirectUploadIntent intent, Guid mediaId, string uploadMethod, DateTimeOffset expiresAtUtc);

    private static bool HasProcessedVideo(MediaAsset asset) => asset.MediaType == MediaType.VIDEO && asset.Status == MediaStatus.READY;

    private static string MapMediaType(MediaType value) => value.ToString().ToLowerInvariant();

    private static string MapStatus(MediaStatus value) => value.ToApiName();
}
