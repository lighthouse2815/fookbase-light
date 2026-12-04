using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Stories.DTOs.Responses;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Stories.Services;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Stories.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class StoriesMapper
{
    internal static partial StoryMediaAccessResponse ToMediaAccessResponse(MediaReadUrlResponse access);

    internal static partial StoryResponse ToStoryResponse(
        Story story, StoryAuthorResponse author, StoryMediaResponse media, bool isViewed, bool canManage,
        int? viewerCount, int reactionCount, string? viewerReaction);

    [MapValue(nameof(StoryAuthorResponse.Username), "")]
    internal static partial StoryAuthorResponse ToAuthorResponse(StoriesService.ProfileRow profile);

    [MapProperty(nameof(MediaAsset.Id), nameof(StoryMediaResponse.MediaId))]
    internal static partial StoryMediaResponse ToMediaResponse(
        MediaAsset asset, string contentType, string accessPath, string? posterAccessPath);

    [MapValue(nameof(StoryViewerResponse.Username), "")]
    internal static partial StoryViewerResponse ToViewerResponse(
        StoriesService.ProfileRow profile, DateTimeOffset viewedAtUtc, string? reactionType);

    private static string MapPrivacy(PostPrivacy privacy) => privacy switch
    {
        PostPrivacy.PUBLIC => "public",
        PostPrivacy.FRIENDS => "friends",
        _ => "onlyMe"
    };

    private static string MapMediaType(MediaType value) => value.ToString().ToLowerInvariant();
}
