using System.Text.RegularExpressions;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Posts.Common;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Posts.Services;

public sealed class HashtagsService(
    HashtagsRepository repository,
    PostAccessService postAccess,
    PostResponseLoader postResponses,
    UserBlockService userBlockService,
    IDataProtectionProvider protectionProvider,
    TimeProvider timeProvider)
{
    public const int DefaultPageSize = 20;
    private const int MaximumPageSize = 50;
    private const int MaximumHashtagsPerPost = 20;

    private static readonly Regex HashtagPattern = new(
        @"(?<![\p{L}\p{N}_])#(?<tag>[\p{L}\p{N}_]{1,50})(?![\p{L}\p{N}_])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public async Task<IReadOnlyList<HashtagCountResponse>> GetTopPublicHashtagsAsync(
        int days, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var recentPosts = repository.QueryRecentHashtagPosts(now.AddDays(-days), now);
        var publicPosts = postAccess.VisibleNonEventPosts(recentPosts, null);
        return await repository.LoadTopHashtagsAsync(publicPosts, cancellationToken);
    }

    public async Task<HashtagPostsPageResponse> GetHashtagPostsAsync(
        Guid? viewerUserId,
        string tagValue,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (limit is < 1 or > MaximumPageSize)
        {
            throw new BusinessException(ErrorCode.INVALID_HASHTAG_LIMIT with
            {
                Message = $"Số bài viết mỗi trang phải từ 1 đến {MaximumPageSize}."
            });
        }

        if (!TryNormalizeHashtag(tagValue, out var tag))
        {
            throw new BusinessException(ErrorCode.INVALID_HASHTAG);
        }

        var cursorPurpose = $"hashtag:{tag}";
        HashtagCursor? cursor;
        try
        {
            cursor = SocialInteractionsCursor.Decode<HashtagCursor>(protectionProvider, cursorValue, viewerUserId, cursorPurpose);
        }
        catch (FormatException)
        {
            throw new BusinessException(ErrorCode.INVALID_HASHTAG_CURSOR);
        }

        PostViewerContext? viewer = null;
        if (viewerUserId is Guid userId)
        {
            var relationships = await userBlockService.GetAccessSnapshotAsync(userId, cancellationToken);
            viewer = new PostViewerContext(userId, relationships.FriendUserIds, relationships.BlockedUserIds);
        }

        var visible = new List<Post>(limit + 1);
        var scanCursor = cursor;
        while (visible.Count <= limit)
        {
            var query = repository.QueryPostsByHashtag(tag);
            if (scanCursor is not null)
            {
                query = query.Where(post => post.CreatedAtUtc < scanCursor.CreatedAtUtc ||
                    post.CreatedAtUtc == scanCursor.CreatedAtUtc && post.Id.CompareTo(scanCursor.PostId) < 0);
            }

            var candidates = await query
                .OrderByDescending(post => post.CreatedAtUtc)
                .ThenByDescending(post => post.Id)
                .Take(MaximumPageSize * 2)
                .ToListAsync(cancellationToken);
            if (candidates.Count == 0)
            {
                break;
            }

            foreach (var candidate in candidates)
            {
                scanCursor = new HashtagCursor(candidate.CreatedAtUtc, candidate.Id);
                if (await postAccess.CanViewPostAsync(candidate, viewer, cancellationToken))
                {
                    visible.Add(candidate);
                    if (visible.Count > limit)
                    {
                        break;
                    }
                }
            }

            if (visible.Count > limit || candidates.Count < MaximumPageSize * 2)
            {
                break;
            }
        }

        var items = visible.Take(limit).ToList();
        var nextCursor = visible.Count > limit
            ? SocialInteractionsCursor.Encode(
                protectionProvider, new HashtagCursor(items[^1].CreatedAtUtc, items[^1].Id), viewerUserId, cursorPurpose)
            : null;
        return new(
            tag,
            await postResponses.LoadResponsesAsync(items, viewerUserId, cancellationToken),
            nextCursor);
    }

    public async Task<IReadOnlyList<HashtagSearchResult>> SearchHashtagsAsync(
        string query,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var normalized = query.Trim().TrimStart('#').ToLowerInvariant();
        if (normalized.Length == 0)
        {
            return [];
        }

        return await repository.LoadHashtagsAsync(normalized, limit, cancellationToken);
    }

    internal async Task SynchronizeAsync(Post post, CancellationToken cancellationToken)
    {
        var existing = await repository.LoadPostHashtagsForUpdateAsync(post.Id, cancellationToken);
        repository.RemovePostHashtags(existing);

        var parsed = ParseHashtags(post.Content);
        if (parsed.Count == 0)
        {
            return;
        }

        var names = parsed.Select(tag => tag.NormalizedName).Distinct().ToArray();
        var hashtags = await repository.LoadHashtagsByNameAsync(names, cancellationToken);
        foreach (var parsedTag in parsed)
        {
            if (!hashtags.TryGetValue(parsedTag.NormalizedName, out var hashtag))
            {
                hashtag = new Hashtag(
                    Guid.NewGuid(), parsedTag.NormalizedName, parsedTag.DisplayName, timeProvider.GetUtcNow());
                await repository.InsertAsync(hashtag, cancellationToken: cancellationToken);
                hashtags[parsedTag.NormalizedName] = hashtag;
            }
        }

        foreach (var hashtagId in hashtags.Values.Select(hashtag => hashtag.Id).Distinct())
        {
            repository.AddPostHashtag(new PostHashtag(post.Id, hashtagId));
        }
    }

    private static List<ParsedHashtag> ParseHashtags(string content) =>
        HashtagPattern.Matches(content)
            .Select(match => match.Groups["tag"].Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MaximumHashtagsPerPost)
            .Select(tag => new ParsedHashtag(tag.ToLowerInvariant(), tag))
            .ToList();

    private static bool TryNormalizeHashtag(string value, out string normalizedName)
    {
        normalizedName = value.Trim().TrimStart('#').ToLowerInvariant();
        return normalizedName.Length is > 0 and <= 50 &&
            normalizedName.All(character => char.IsLetterOrDigit(character) || character == '_');
    }

    private sealed record HashtagCursor(DateTimeOffset CreatedAtUtc, Guid PostId);
    private sealed record ParsedHashtag(string NormalizedName, string DisplayName);
}

public sealed record HashtagSearchResult(string NormalizedName, string DisplayName);
