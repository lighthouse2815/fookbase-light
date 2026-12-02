using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Users.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class PostResponseLoader(PostsRepository repository)
{
    public async Task<IReadOnlyList<PostResponse>> LoadResponsesAsync(
        IReadOnlyList<Post> posts,
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (posts.Count == 0)
        {
            return [];
        }

        var postIds = posts.Select(post => post.Id).ToArray();
        var commentCounts = await repository.LoadCommentCountsAsync(postIds, cancellationToken);
        var shareCounts = await repository.LoadShareCountsAsync(postIds, cancellationToken);
        var reactionCounts = await (await repository.QueryReactionCountsAsync(postIds))
            .GroupBy(reaction => new { reaction.PostId, reaction.Type })
            .Select(group => new { group.Key.PostId, group.Key.Type, Count = group.Count() })
            .ToListAsync(cancellationToken);
        var viewerReactions = viewerUserId is null
            ? []
            : await repository.LoadViewerReactionsAsync(postIds, viewerUserId.Value, cancellationToken);
        var savedPostIds = viewerUserId is null
            ? new HashSet<Guid>()
            : await repository.LoadSavedPostIdsAsync(postIds, viewerUserId.Value, cancellationToken);
        var attachments = await repository.LoadAttachmentsAsync(postIds, cancellationToken);
        var mentionRows = await (await repository.QueryPostMentionsAsync(postIds))
            .Select(mention => new ContentMentionRow(
                mention.PostId,
                mention.MentionedUserId,
                mention.StartIndex,
                mention.Length))
            .ToListAsync(cancellationToken);
        var mentionedUserIds = mentionRows.Select(mention => mention.UserId).Distinct().ToArray();
        var mentionedProfiles = mentionedUserIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await repository.LoadMentionedProfilesAsync(mentionedUserIds, cancellationToken);

        var pageIds = posts.Where(post => post.ContainerType == PostContainerType.PAGE).Select(post => post.ContainerId).Distinct().ToArray();
        var pages = pageIds.Length == 0
            ? new Dictionary<Guid, PagePostIdentity>()
            : await (await repository.QueryPagesAsync(pageIds))
                .Select(page => new PagePostIdentity(page.Id, page.Username, page.Name, page.AvatarMediaId))
                .ToDictionaryAsync(page => page.Id, cancellationToken);
        var authorUserIds = posts.Where(post => post.ContainerType != PostContainerType.PAGE)
            .Select(post => post.AuthorUserId)
            .Distinct()
            .ToArray();
        var authors = authorUserIds.Length == 0
            ? new Dictionary<Guid, UserPostIdentity>()
            : await (await repository.QueryAuthorProfilesAsync(authorUserIds))
                .Select(profile => new UserPostIdentity(
                    profile.UserId,
                    profile.User.UserName,
                    profile.DisplayName,
                    UserProfileRoutes.AvatarUrl(profile.UserId, profile.AvatarMediaId)))
                .ToDictionaryAsync(profile => profile.UserId, cancellationToken);
        var missingAuthorUserIds = authorUserIds.Where(authorUserId => !authors.ContainsKey(authorUserId)).ToArray();
        var fallbackAuthorUsernames = missingAuthorUserIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await repository.LoadFallbackAuthorUsernamesAsync(missingAuthorUserIds, cancellationToken);

        return posts.Select(post =>
        {
            var page = post.ContainerType == PostContainerType.PAGE ? pages.GetValueOrDefault(post.ContainerId) : null;
            var author = authors.GetValueOrDefault(post.AuthorUserId);
            var fallbackUsername = fallbackAuthorUsernames.GetValueOrDefault(post.AuthorUserId);
            var username = PublicProfileHandle.From(author?.Username ?? fallbackUsername ?? string.Empty);
            var displayName = PublicProfileHandle.From(author?.DisplayName ?? fallbackUsername ?? string.Empty);
            var displayAuthor = page is null
                ? new PostDisplayIdentityResponse(
                    "user",
                    post.AuthorUserId,
                    username,
                    string.IsNullOrWhiteSpace(displayName)
                        ? (string.IsNullOrWhiteSpace(username) ? "Người dùng" : username)
                        : displayName,
                    author?.AvatarUrl)
                : new PostDisplayIdentityResponse(
                    "page",
                    page.Id,
                    page.Username,
                    page.Name,
                    page.AvatarMediaId is null ? null : $"/api/pages/{page.Id}/avatar");
            return PostsMapper.ToPostResponse(
                post,
                page is null ? post.AuthorUserId : null,
                attachments.Where(x => x.PostId == post.Id).Select(x => x.MediaId).ToList(),
                commentCounts.GetValueOrDefault(post.Id),
                reactionCounts
                    .Where(item => item.PostId == post.Id)
                    .ToDictionary(item => item.Type.ToString().ToLowerInvariant(), item => item.Count),
                viewerReactions.GetValueOrDefault(post.Id),
                displayAuthor,
                mentionRows
                    .Where(mention => mention.SourceId == post.Id && mentionedProfiles.ContainsKey(mention.UserId))
                    .OrderBy(mention => mention.StartIndex)
                    .Select(mention => PostsMapper.ToMentionResponse(mention, mentionedProfiles[mention.UserId]))
                    .ToList(),
                shareCounts.GetValueOrDefault(post.Id),
                savedPostIds.Contains(post.Id));
        }).ToList();
    }

    private sealed record PagePostIdentity(Guid Id, string Username, string Name, Guid? AvatarMediaId);

    private sealed record UserPostIdentity(Guid UserId, string? Username, string DisplayName, string? AvatarUrl);
}
