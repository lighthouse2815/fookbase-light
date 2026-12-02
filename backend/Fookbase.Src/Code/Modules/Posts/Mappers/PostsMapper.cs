using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Posts.Services;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Posts.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class PostsMapper
{
    internal static partial MediaAccessResponse ToMediaAccessResponse(MediaReadUrlResponse access);

    internal static PostResponse ToPostResponse(
        Post post, Guid? authorUserId, IReadOnlyList<Guid> mediaIds, int commentCount,
        IReadOnlyDictionary<string, int> reactionCounts, string? viewerReaction, PostDisplayIdentityResponse displayAuthor,
        IReadOnlyList<ContentMentionResponse> mentions, int shareCount, bool viewerHasSaved) =>
        MapPost(post, authorUserId, mediaIds, commentCount, reactionCounts, viewerReaction,
            displayAuthor, post.ContainerType.ToString().ToLowerInvariant(), mentions,
            post.PostType == PostType.REEL ? "reel" : "standardPost", shareCount, post.IsPinned, viewerHasSaved);

    internal static PostResponse ToEmptyPostResponse(Post post, IReadOnlyList<Guid> mediaIds) =>
        MapPost(post, post.ContainerType == PostContainerType.PAGE ? null : post.AuthorUserId, mediaIds, 0,
            new Dictionary<string, int>(), null, null, null, null, "standardPost", 0, false, false);

    private static partial PostResponse MapPost(
        Post post, Guid? authorUserId, IReadOnlyList<Guid> mediaIds, int commentCount,
        IReadOnlyDictionary<string, int> reactionCounts, string? viewerReaction, PostDisplayIdentityResponse? displayAuthor,
        string? containerType, IReadOnlyList<ContentMentionResponse>? mentions, string contentType,
        int shareCount, bool isPinned, bool viewerHasSaved);

    [MapProperty(nameof(Comment.AuthorUserId), nameof(CommentResponse.AuthorUserId))]
    internal static partial CommentResponse ToCommentResponse(
        Comment comment, IReadOnlyDictionary<string, int> reactionCounts, string? viewerReaction,
        IReadOnlyList<ContentMentionResponse> mentions, CommentAuthorResponse? author);

    internal static partial CommentAuthorResponse ToCommentAuthorResponse(PostCommentsService.CommentAuthorProfile author);

    internal static partial PostReactionResponse ToReactionResponse(
        PostReactionsService.ReactionListRow reaction, string username, string displayName, string? avatarUrl,
        string relationshipStatus, Guid? relationshipRequestId);

    internal static partial PostShareResponse ToShareResponse(PostShare share, PostResponse originalPost);

    internal static partial ContentMentionResponse ToMentionResponse(ContentMentionRow mention, string username);

    internal static string PrivacyName(PostPrivacy privacy) => privacy switch
    {
        PostPrivacy.PUBLIC => "public",
        PostPrivacy.FRIENDS => "friends",
        PostPrivacy.ONLY_ME => "onlyMe",
        _ => throw new ArgumentOutOfRangeException(nameof(privacy), privacy, null)
    };

    private static string MapReactionType(ReactionType value) => value.ToString().ToLowerInvariant();

    private static string MapDestinationType(PostShareDestinationType value) => value.ToString().ToLowerInvariant();
}
