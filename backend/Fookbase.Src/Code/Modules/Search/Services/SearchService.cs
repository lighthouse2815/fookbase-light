using Fookbase.Api.Modules.Search.Mappers;
using Fookbase.Api.Modules.Search.Repositories;
using Microsoft.AspNetCore.WebUtilities;
using Fookbase.Api.Modules.Events.Domain.Enums;
using Fookbase.Api.Modules.Media.Domain.Enums;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Modules.Search.Domain.Enums;
using Fookbase.Api.Modules.Search.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Repositories;
using ProfileImageUrls = Fookbase.Api.Modules.Profile.Common.ProfileImageUrls;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Search.Services;

public sealed class SearchService(
    SearchRepository repository,
    RelationshipQueryService relationshipQueries,
    PostResponseLoader postResponses,
    PostsRepository postsRepository,
    UserProfileRepository authorProfiles,
    HashtagsService hashtagsService)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 50;
    public const int DefaultSuggestionLimit = 5;

    private const int MinimumQueryLength = 2;
    private const int MaximumQueryLength = 100;
    private const int AllPreviewLimit = 5;
    private const string CursorVersion = "search-v1";

    public async Task<PagedResponse<UserProfileSummaryResponse>> SearchProfilesAsync(
        string? query,
        int offset,
        int limit,
        Guid viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var normalizedQuery = query?.Trim().ToLowerInvariant();
        var (items, total) = await repository.SearchProfilesAsync(
            normalizedQuery,
            offset,
            limit,
            viewerUserId,
            cancellationToken);

        return new PagedResponse<UserProfileSummaryResponse>(
            items,
            offset,
            limit,
            total);
    }

    public async Task<ApplicationResult<GlobalSearchResponse>> SearchAsync(
        Guid viewerUserId,
        string? queryValue,
        string? typeValue,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (!TryNormalizeQuery(queryValue, out var query, out var validationError))
        {
            return Failure<GlobalSearchResponse>(validationError!);
        }

        if (!TryParseType(typeValue, out var type))
        {
            return Validation<GlobalSearchResponse>(
                "invalid_search_type",
                "Type must be one of: all, people, groups, pages, posts, reels, events.");
        }

        if (limit is < 1 or > MaximumPageSize)
        {
            return Validation<GlobalSearchResponse>(
                "invalid_search_limit",
                $"Limit must be between 1 and {MaximumPageSize}.");
        }

        if (type == SearchType.ALL && !string.IsNullOrWhiteSpace(cursorValue))
        {
            return Validation<GlobalSearchResponse>(
                "invalid_search_cursor",
                "All search does not support a cursor.");
        }

        var context = await CreateContextAsync(viewerUserId, cancellationToken);
        if (type == SearchType.ALL)
        {
            var previewLimit = Math.Min(limit, AllPreviewLimit);
            var people = await SearchPeopleAsync(context, query, null, previewLimit, cancellationToken);
            var groups = await SearchGroupsAsync(context, query, null, previewLimit, cancellationToken);
            var pages = await SearchPagesAsync(context, query, null, previewLimit, cancellationToken);
            var posts = await SearchPostsAsync(context, query, null, previewLimit, cancellationToken);
            var reels = await SearchReelsAsync(context, query, null, previewLimit, cancellationToken);
            var events = await SearchEventsAsync(query, null, previewLimit, cancellationToken);
            var hashtags = (await hashtagsService.SearchHashtagsAsync(query, previewLimit, cancellationToken))
                .Select(SearchMapper.ToHashtagResponse)
                .ToList();
            return ApplicationResult<GlobalSearchResponse>.Success(new(
                people.Items,
                groups.Items,
                pages.Items,
                posts.Items,
                reels.Items,
                null,
                hashtags,
                events.Items));
        }

        if (!TryDecodeCursor(cursorValue, type, query, out var cursor))
        {
            return Validation<GlobalSearchResponse>("invalid_search_cursor", "The search cursor is invalid.");
        }

        return type switch
        {
            SearchType.PEOPLE => ToGlobal(await SearchPeopleAsync(context, query, cursor, limit, cancellationToken)),
            SearchType.GROUPS => ToGlobal(await SearchGroupsAsync(context, query, cursor, limit, cancellationToken)),
            SearchType.PAGES => ToGlobal(await SearchPagesAsync(context, query, cursor, limit, cancellationToken)),
            SearchType.POSTS => ToGlobal(await SearchPostsAsync(context, query, cursor, limit, cancellationToken)),
            SearchType.REELS => ToGlobal(await SearchReelsAsync(context, query, cursor, limit, cancellationToken)),
            SearchType.EVENTS => ToGlobal(await SearchEventsAsync(query, cursor, limit, cancellationToken)),
            _ => throw new ArgumentOutOfRangeException(nameof(type), type, null)
        };
    }

    public async Task<ApplicationResult<SearchSuggestionsResponse>> GetSuggestionsAsync(
        Guid viewerUserId,
        string? queryValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (!TryNormalizeQuery(queryValue, out var query, out var validationError))
        {
            return Failure<SearchSuggestionsResponse>(validationError!);
        }

        if (limit is < 1 or > DefaultSuggestionLimit)
        {
            return Validation<SearchSuggestionsResponse>(
                "invalid_search_limit",
                $"Limit must be between 1 and {DefaultSuggestionLimit}.");
        }

        var context = await CreateContextAsync(viewerUserId, cancellationToken);
        var people = await SearchPeopleAsync(context, query, null, limit, cancellationToken);
        var groups = await SearchGroupsAsync(context, query, null, limit, cancellationToken);
        var pages = await SearchPagesAsync(context, query, null, limit, cancellationToken);
        return ApplicationResult<SearchSuggestionsResponse>.Success(new(
            people.Items,
            groups.Items,
            pages.Items));
    }

    private async Task<SearchPage<SearchPersonResponse>> SearchPeopleAsync(
        SearchContext context,
        string query,
        SearchCursor? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        if (cursor is not null && cursor.Name is null)
        {
            return new([], null);
        }

        var rows = await repository.SearchPeopleAsync(context.Viewer, query, cursor?.Rank, cursor?.Name, cursor?.Id, limit, cancellationToken);
        var visible = rows.Take(limit).ToList();
        var profiles = await authorProfiles.LoadAuthorIdentitiesAsync(visible.Select(person => person.UserId), cancellationToken);
        return new(
            visible.Select(person => SearchMapper.ToPersonResponse(person,
                profiles.GetValueOrDefault(person.UserId)?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar())).ToList(),
            rows.Count > limit ? EncodeCursor(SearchType.PEOPLE, query, visible[^1].Rank, visible[^1].UserId,
                name: visible[^1].DisplayName) : null);
    }

    private async Task<SearchPage<SearchGroupResponse>> SearchGroupsAsync(
        SearchContext context,
        string query,
        SearchCursor? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var exact = query;
        var prefix = query + "%";
        var contains = "%" + query + "%";
        if (cursor is not null && cursor.Count is null)
        {
            return new([], null);
        }

        var rows = await repository.SearchGroupsAsync(context.Viewer.UserId, query, cursor?.Rank, cursor?.Count, cursor?.Id, limit, cancellationToken);
        var visible = rows.Take(limit).ToList();
        return new(
            visible.Select(SearchMapper.ToGroupResponse).ToList(),
            rows.Count > limit ? EncodeCursor(SearchType.GROUPS, query, visible[^1].Rank, visible[^1].GroupId,
                count: visible[^1].MemberCount) : null);
    }

    private async Task<SearchPage<SearchPageResponse>> SearchPagesAsync(
        SearchContext context,
        string query,
        SearchCursor? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var exact = query;
        var prefix = query + "%";
        var contains = "%" + query + "%";
        if (cursor is not null && cursor.Count is null)
        {
            return new([], null);
        }

        var rows = await repository.SearchPagesAsync(context.Viewer.UserId, query, cursor?.Rank, cursor?.Count, cursor?.Id, limit, cancellationToken);
        var visible = rows.Take(limit).ToList();
        return new(
            visible.Select(SearchMapper.ToPageResponse).ToList(),
            rows.Count > limit ? EncodeCursor(SearchType.PAGES, query, visible[^1].Rank, visible[^1].PageId,
                count: visible[^1].FollowerCount) : null);
    }

    private async Task<SearchPage<SearchPostResponse>> SearchPostsAsync(
        SearchContext context,
        string query,
        SearchCursor? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var exact = query;
        var prefix = query + "%";
        var contains = "%" + query + "%";
        var ranked = VisibleStandardPosts(context)
            .Where(post => EF.Functions.ILike(post.Content, contains))
            .Select(post => new
            {
                Post = post,
                Rank = EF.Functions.ILike(post.Content, exact) ? 0 :
                    EF.Functions.ILike(post.Content, prefix) ? 1 : 2
            });
        if (cursor is not null)
        {
            if (cursor.Ticks is null)
            {
                return new([], null);
            }

            var createdAtUtc = new DateTimeOffset(new DateTime(cursor.Ticks.Value, DateTimeKind.Utc));
            ranked = ranked.Where(item =>
                item.Rank > cursor.Rank ||
                item.Rank == cursor.Rank &&
                (item.Post.CreatedAtUtc < createdAtUtc ||
                 item.Post.CreatedAtUtc == createdAtUtc && item.Post.Id.CompareTo(cursor.Id) > 0));
        }

        var rows = await ranked
            .OrderBy(item => item.Rank)
            .ThenByDescending(item => item.Post.CreatedAtUtc)
            .ThenBy(item => item.Post.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var visible = rows.Take(limit).Select(item => item.Post).ToList();
        var responses = await postResponses.LoadResponsesAsync(visible, context.Viewer.UserId, cancellationToken);
        var groupIds = visible.Where(post => post.ContainerType == PostContainerType.GROUP)
            .Select(post => post.ContainerId).Distinct().ToArray();
        var groupNames = groupIds.Length == 0 ? [] : await repository.LoadGroupNamesAsync(groupIds, cancellationToken);
        var postsById = visible.ToDictionary(post => post.Id);
        return new(
            responses.Select(item =>
            {
                var post = postsById[item.Id];
                var groupName = post.ContainerType == PostContainerType.GROUP
                    ? groupNames.GetValueOrDefault(post.ContainerId)
                    : null;
                return SearchMapper.ToPostResponse(item, post.ContainerId, groupName);
            }).ToList(),
            rows.Count > limit ? EncodeCursor(SearchType.POSTS, query, rows[limit - 1].Rank, rows[limit - 1].Post.Id,
                ticks: rows[limit - 1].Post.CreatedAtUtc.UtcDateTime.Ticks) : null);
    }

    private async Task<SearchPage<SearchEventResponse>> SearchEventsAsync(
        string query,
        SearchCursor? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        if (cursor is not null && cursor.Ticks is null)
        {
            return new([], null);
        }

        var rows = await repository.SearchEventsAsync(query, cursor?.Ticks, cursor?.Id, limit, cancellationToken);
        var visible = rows.Take(limit).ToList();
        var groupIds = visible.Where(x => x.HostType == EventHostType.GROUP).Select(x => x.HostId).ToArray();
        var pageIds = visible.Where(x => x.HostType == EventHostType.PAGE).Select(x => x.HostId).ToArray();
        var userIds = visible.Where(x => x.HostType == EventHostType.USER).Select(x => x.HostId).ToArray();
        var names = await repository.LoadHostNamesAsync(groupIds, pageIds, userIds, cancellationToken);
        return new(visible.Select(item => SearchMapper.ToEventResponse(item, names.GetValueOrDefault(item.HostId, "Event host"))).ToList(),
            rows.Count > limit ? EncodeCursor(SearchType.EVENTS, query, 0, visible[^1].Id, ticks: visible[^1].StartsAtUtc.UtcTicks) : null);
    }

    private async Task<SearchPage<SearchReelResponse>> SearchReelsAsync(
        SearchContext context,
        string query,
        SearchCursor? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var reelCandidates = repository.QueryVisibleReels(context.Viewer);
        var exact = query;
        var prefix = query + "%";
        var contains = "%" + query + "%";
        var ranked = reelCandidates
            .Where(post => EF.Functions.ILike(post.Content, contains))
            .Select(post => new
            {
                Post = post,
                Rank = EF.Functions.ILike(post.Content, exact) ? 0 :
                    EF.Functions.ILike(post.Content, prefix) ? 1 : 2
            });
        if (cursor is not null)
        {
            if (cursor.Ticks is null)
            {
                return new([], null);
            }

            var createdAtUtc = new DateTimeOffset(new DateTime(cursor.Ticks.Value, DateTimeKind.Utc));
            ranked = ranked.Where(item =>
                item.Rank > cursor.Rank ||
                item.Rank == cursor.Rank &&
                (item.Post.CreatedAtUtc < createdAtUtc ||
                 item.Post.CreatedAtUtc == createdAtUtc && item.Post.Id.CompareTo(cursor.Id) > 0));
        }

        var rows = await ranked
            .OrderBy(item => item.Rank)
            .ThenByDescending(item => item.Post.CreatedAtUtc)
            .ThenBy(item => item.Post.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var visible = rows.Take(limit).Select(item => item.Post).ToList();
        var responses = await LoadReelResponsesAsync(visible, cancellationToken);
        return new(
            responses,
            rows.Count > limit ? EncodeCursor(SearchType.REELS, query, rows[limit - 1].Rank, rows[limit - 1].Post.Id,
                ticks: rows[limit - 1].Post.CreatedAtUtc.UtcDateTime.Ticks) : null);
    }

    private IQueryable<Post> VisibleStandardPosts(SearchContext context)
    {
        var viewer = context.Viewer;
        var profilePosts = repository.QueryProfilePosts(viewer);
        var groupPosts =
            repository.QueryGroupPosts(viewer);
        var pagePosts =
            repository.QueryPagePosts();
        return profilePosts.Concat(groupPosts).Concat(pagePosts);
    }

    private async Task<IReadOnlyList<SearchReelResponse>> LoadReelResponsesAsync(
        IReadOnlyList<Post> reels,
        CancellationToken cancellationToken)
    {
        if (reels.Count == 0)
        {
            return [];
        }

        var reelIds = reels.Select(reel => reel.Id).ToArray();
        var authorIds = reels.Select(reel => reel.AuthorUserId).Distinct().ToArray();
        var mediaRows = await repository.LoadReelMediaAsync(reelIds, cancellationToken);
        var authors = await authorProfiles.LoadAuthorIdentitiesAsync(authorIds, cancellationToken);
        var statsByPost = await postsRepository.LoadStatsAsync(reelIds, cancellationToken);

        return reels.Select(reel =>
        {
            var media = mediaRows[reel.Id];
            var profile = authors.GetValueOrDefault(reel.AuthorUserId);
            var stats = statsByPost.GetValueOrDefault(reel.Id);
            return SearchMapper.ToReelResponse(
                reel,
                new SearchReelAuthorResponse(
                    reel.AuthorUserId,
                    string.Empty,
                    profile?.DisplayName ?? "Người dùng",
                    profile?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar()),
                SearchMapper.ToReelMediaResponse(media),
                stats?.CommentCount ?? 0,
                stats?.ReactionsByType.Sum() ?? 0,
                stats?.ViewCount ?? 0);
        }).ToList();
    }

    private async Task<SearchContext> CreateContextAsync(Guid viewerUserId, CancellationToken cancellationToken)
    {
        var relationships = await relationshipQueries.GetAccessSnapshotAsync(viewerUserId, cancellationToken);
        return new(new PostViewerContext(
            viewerUserId,
            relationships.FriendUserIds,
            relationships.BlockedUserIds));
    }

    private static ApplicationResult<GlobalSearchResponse> ToGlobal(SearchPage<SearchPersonResponse> page) =>
        ApplicationResult<GlobalSearchResponse>.Success(new(page.Items, [], [], [], [], page.NextCursor));

    private static ApplicationResult<GlobalSearchResponse> ToGlobal(SearchPage<SearchGroupResponse> page) =>
        ApplicationResult<GlobalSearchResponse>.Success(new([], page.Items, [], [], [], page.NextCursor));

    private static ApplicationResult<GlobalSearchResponse> ToGlobal(SearchPage<SearchPageResponse> page) =>
        ApplicationResult<GlobalSearchResponse>.Success(new([], [], page.Items, [], [], page.NextCursor));

    private static ApplicationResult<GlobalSearchResponse> ToGlobal(SearchPage<SearchPostResponse> page) =>
        ApplicationResult<GlobalSearchResponse>.Success(new([], [], [], page.Items, [], page.NextCursor));

    private static ApplicationResult<GlobalSearchResponse> ToGlobal(SearchPage<SearchReelResponse> page) =>
        ApplicationResult<GlobalSearchResponse>.Success(new([], [], [], [], page.Items, page.NextCursor));

    private static ApplicationResult<GlobalSearchResponse> ToGlobal(SearchPage<SearchEventResponse> page) =>
        ApplicationResult<GlobalSearchResponse>.Success(new([], [], [], [], [], page.NextCursor, null, page.Items));

    private static bool TryNormalizeQuery(string? queryValue, out string query, out ApplicationError? error)
    {
        query = queryValue?.Trim() ?? string.Empty;
        if (query.Length < MinimumQueryLength || query.Length > MaximumQueryLength)
        {
            error = new ApplicationError(
                "invalid_search_query",
                $"Query must contain between {MinimumQueryLength} and {MaximumQueryLength} characters after trimming.",
                ApplicationErrorType.VALIDATION);
            return false;
        }

        error = null;
        return true;
    }

    private static bool TryParseType(string? value, out SearchType type)
    {
        type = value?.Trim().ToLowerInvariant() switch
        {
            null or "" or "all" => SearchType.ALL,
            "people" => SearchType.PEOPLE,
            "groups" => SearchType.GROUPS,
            "pages" => SearchType.PAGES,
            "posts" => SearchType.POSTS,
            "reels" => SearchType.REELS,
            "events" => SearchType.EVENTS,
            _ => SearchType.INVALID
        };
        return type != SearchType.INVALID;
    }

    private static bool TryDecodeCursor(string? value, SearchType type, string query, out SearchCursor? cursor)
    {
        cursor = null;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        try
        {
            var payload = JsonSerializer.Deserialize<SearchCursor>(WebEncoders.Base64UrlDecode(value));
            if (payload is null ||
                payload.Version != CursorVersion ||
                payload.Type != TypeName(type) ||
                payload.QueryHash != QueryHash(type, query) ||
                payload.Id == Guid.Empty ||
                payload.Rank < 0)
            {
                return false;
            }

            cursor = payload;
            return true;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or ArgumentException)
        {
            return false;
        }
    }

    private static string EncodeCursor(
        SearchType type,
        string query,
        int rank,
        Guid id,
        string? name = null,
        int? count = null,
        long? ticks = null)
    {
        var payload = new SearchCursor(CursorVersion, TypeName(type), QueryHash(type, query), rank, id, name, count, ticks);
        return WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payload));
    }

    private static string QueryHash(SearchType type, string query) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(TypeName(type) + ":" + query)));

    private static string TypeName(SearchType type) => type.ToString().ToLowerInvariant();

    private static ApplicationResult<T> Validation<T>(string code, string message) =>
        ApplicationResult<T>.Failure(new ApplicationError(code, message, ApplicationErrorType.VALIDATION));

    private static ApplicationResult<T> Failure<T>(ApplicationError error) => ApplicationResult<T>.Failure(error);

    private sealed record SearchContext(PostViewerContext Viewer);

    private sealed record SearchPage<T>(IReadOnlyList<T> Items, string? NextCursor);

    private sealed record SearchCursor(
        string Version,
        string Type,
        string QueryHash,
        int Rank,
        Guid Id,
        string? Name,
        int? Count,
        long? Ticks);
}
