using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Reels.DTOs.Responses;
using Fookbase.Api.Modules.Reels.Repositories;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Reels.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class ReelsMapper
{
    internal static partial ReelMediaAccessResponse ToMediaAccessResponse(MediaReadUrlResponse access);

    [MapProperty(nameof(Post.Content), nameof(ReelResponse.Caption))]
    internal static partial ReelResponse ToReelResponse(
        Post reel, ReelAuthorResponse author, ReelVideoResponse video, int commentCount, int reactionCount,
        IReadOnlyDictionary<string, int> reactionCounts, string? viewerReaction, long viewCount, long completionCount,
        bool viewerHasSaved, bool viewerFollowsAuthor, IReadOnlyList<ContentMentionResponse> mentions);

    internal static partial ReelVideoResponse ToVideoResponse(
        ReelsRepository.ReelMediaRow media, string contentType, string videoAccessPath, string posterAccessPath);

    private static string MapPrivacy(PostPrivacy privacy) => PostsMapper.PrivacyName(privacy);
}
