using Fookbase.Api.Modules.Feed.DTOs.Responses;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Reels.DTOs.Responses;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Feed.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class FeedMapper
{
    internal static partial FeedShareResponse ToShareResponse(
        PostShare share, FeedAuthorResponse actor, PostDisplayIdentityResponse originalAuthor, PostResponse originalPost);

    [MapProperty(nameof(MediaAsset.Id), nameof(FeedMediaResponse.MediaId))]
    internal static partial FeedMediaResponse ToMediaResponse(MediaAsset asset);

    [MapProperty(nameof(PostDisplayIdentityResponse.Name), nameof(FeedAuthorResponse.DisplayName))]
    internal static partial FeedAuthorResponse ToAuthorResponse(PostDisplayIdentityResponse author, Guid? userId);

    internal static partial FeedItemResponse ToItemResponse(
        PostResponse summary, Guid id, string content, DateTimeOffset createdAtUtc, DateTimeOffset? updatedAtUtc,
        FeedAuthorResponse author, IReadOnlyList<Guid> mediaIds, IReadOnlyList<FeedMediaResponse> media,
        int reactionCount, string contentType, string containerType, FeedContainerResponse container,
        PostDisplayIdentityResponse displayAuthor, ReelVideoResponse? video, bool isSuggested,
        IReadOnlyList<ContentMentionResponse> mentions, FeedShareResponse? share, string? recommendationReason,
        string? textBackground);

    private static string MapMediaType(MediaType value) => value.ToString().ToLowerInvariant();
}
