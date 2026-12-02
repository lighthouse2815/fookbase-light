using Fookbase.Api.Modules.Feed.Mappers;
using Fookbase.Api.Modules.Feed.Repositories;
using Fookbase.Api.Modules.Media.Domain.Enums;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fookbase.Api.Modules.Feed.Config;
using Fookbase.Api.Modules.Feed.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Modules.Reels.DTOs.Responses;
using Fookbase.Api.Modules.Reels.Repositories;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using PublicProfileHandle = Fookbase.Api.Modules.Users.Common.PublicProfileHandle;
using UserProfileRoutes = Fookbase.Api.Modules.Users.Common.UserProfileRoutes;

namespace Fookbase.Api.Modules.Feed.Services;

public sealed class FeedService(
    FeedRepository repository,
    ReelsRepository reelsRepository,
    RelationshipQueryService relationshipQueries,
    GroupPostAccessService groupPostAccessService,
    PagePostAccessService pagePostAccessService,
    PostAccessService postAccess,
    PostResponseLoader postResponses,
    FeedRankingOptions options,
    FeedRankingService ranking,
    IDataProtectionProvider protectionProvider,
    TimeProvider timeProvider)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 50;
    private const int CursorVersion = 2;
    private readonly string rankingVersion = Convert.ToHexString(
        SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(options))));

    public Task<FeedPageResponse> GetHomeFeedAsync(
        Guid viewerUserId, string? cursorValue, int limit,
        CancellationToken cancellationToken = default) =>
        GetFeedAsync(viewerUserId, cursorValue, limit, following: false, cancellationToken);

    public Task<FeedPageResponse> GetFollowingFeedAsync(
        Guid viewerUserId, string? cursorValue, int limit,
        CancellationToken cancellationToken = default) =>
        GetFeedAsync(viewerUserId, cursorValue, limit, following: true, cancellationToken);

    private async Task<FeedPageResponse> GetFeedAsync(
        Guid viewerUserId, string? cursorValue, int limit, bool following,
        CancellationToken cancellationToken)
    {
        if (limit is < 1 or > MaximumPageSize)
        {
            throw new FormatException("The feed limit is invalid.");
        }

        var protector = protectionProvider.CreateProtector(
            "Fookbase.Feed", CursorVersion.ToString(), viewerUserId.ToString("N"),
            following ? "following" : "home", rankingVersion);
        var session = DecodeCursor(cursorValue, protector);
        // Eligibility is rebuilt for EVERY request, including requests carrying an old cursor.
        var relationships = await relationshipQueries.GetAccessSnapshotAsync(viewerUserId, cancellationToken);
        var viewer = new PostViewerContext(viewerUserId, relationships.FriendUserIds, relationships.BlockedUserIds);
        var posts = repository.QueryPostsAt(session.AsOfUtc);
        var reelsWithReadyVideo = reelsRepository.QueryPostsWithReadyVideo();
        var profile = PostVisibility.ApplyDirectAccess(posts, viewer)
            .Where(post => post.PostType == PostType.STANDARD ||
                reelsWithReadyVideo.Any(reel => reel.Id == post.Id));
        var groups = repository.ApplyGroupMembership(groupPostAccessService.ApplyDirectAccess(posts, viewer), viewerUserId);
        var pages = repository.ApplyPageFollowing(pagePostAccessService.ApplyPublishedAccess(posts), viewerUserId);

        var organic = new List<FeedCandidate>();
        await AddWindowAsync(profile.Where(post => post.AuthorUserId == viewerUserId), options.OwnAffinity);
        await AddWindowAsync(profile.Where(post =>
            relationships.FollowedUserIds.Contains(post.AuthorUserId) &&
            viewer.FriendUserIds.Contains(post.AuthorUserId)), options.FriendAffinity);
        await AddWindowAsync(profile.Where(post =>
            relationships.FollowedUserIds.Contains(post.AuthorUserId) &&
            !viewer.FriendUserIds.Contains(post.AuthorUserId) &&
            post.Privacy == PostPrivacy.PUBLIC), options.FollowedNonFriendProfile);
        await AddWindowAsync(groups, options.GroupAffinity);
        await AddWindowAsync(pages, options.PageAffinity);
        var shares = repository.QuerySharesAt(session.AsOfUtc);
        await AddShareWindowAsync(shares.Where(share =>
            share.DestinationType == PostShareDestinationType.PROFILE &&
            share.DestinationId == viewerUserId), options.OwnAffinity);
        await AddShareWindowAsync(shares.Where(share =>
            share.DestinationType == PostShareDestinationType.PROFILE &&
            share.SharingUserId != viewerUserId &&
            viewer.FriendUserIds.Contains(share.SharingUserId) &&
            !viewer.BlockedUserIds.Contains(share.SharingUserId)), options.FriendAffinity);
        await AddShareWindowAsync(repository.QueryGroupSharesForMember(shares, viewerUserId), options.GroupAffinity);
        await AddShareWindowAsync(repository.QueryFollowedPageShares(shares, viewerUserId), options.PageAffinity);
        organic = (await ranking.RankCandidatesAsync(organic, viewerUserId, session.AsOfUtc, cancellationToken))
            .Where(candidate => session.Organic is null || IsAfterPosition(candidate, session.Organic))
            .ToList();
        organic = organic.OrderByDescending(item => item.Score)
            .ThenByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.SortId).ToList();

        var suggestions = new List<FeedCandidate>();
        if (!following && (organic.Count > 0 || session.OrganicSinceSuggestion >= options.OrganicItemsPerSuggestion))
        {
            var oldest = session.AsOfUtc.AddDays(-options.SuggestedReelMaxAgeDays);
            var discoverable = reelsRepository.ApplyReadyMedia(PostVisibility.ApplyDirectAccess(posts, viewer))
                .Where(post => post.PostType == PostType.REEL && post.Privacy == PostPrivacy.PUBLIC &&
                    post.AuthorUserId != viewerUserId && !relationships.FollowedUserIds.Contains(post.AuthorUserId) &&
                    post.CreatedAtUtc >= oldest);
            suggestions = await LoadWindowAsync(discoverable, options.SuggestedReelAffinity,
                null, session.AsOfUtc, true, cancellationToken);
            var suggestedPosts = PostVisibility.ApplyDirectAccess(posts, viewer)
                .Where(post => post.PostType == PostType.STANDARD && post.Privacy == PostPrivacy.PUBLIC &&
                    post.ContainerType == PostContainerType.PROFILE && post.AuthorUserId != viewerUserId &&
                    !relationships.FollowedUserIds.Contains(post.AuthorUserId));
            suggestions.AddRange(await LoadWindowAsync(suggestedPosts, options.SuggestedReelAffinity,
                null, session.AsOfUtc, true, cancellationToken));
            suggestions = (await ranking.RankCandidatesAsync(suggestions, viewerUserId, session.AsOfUtc, cancellationToken))
                .Where(candidate => session.Suggestion is null || IsAfterPosition(candidate, session.Suggestion))
                .Where(candidate => candidate.Post.AuthorUserId != session.LastSuggestedCreatorId)
                .OrderByDescending(candidate => candidate.Score).ThenByDescending(candidate => candidate.CreatedAtUtc)
                .ThenByDescending(candidate => candidate.SortId).ToList();
        }

        // Organic score order is stable. Discovery uses its own frontier so quota-deferred
        // reels are not accidentally discarded by the organic keyset. Credit spans pages.
        var selection = new List<(FeedCandidate Item, FeedCursor Cursor)>();
        var organicIndex = 0;
        var suggestionIndex = 0;
        var state = session;
        while (selection.Count <= limit)
        {
            FeedCandidate candidate;
            if (!following && state.OrganicSinceSuggestion >= options.OrganicItemsPerSuggestion &&
                suggestionIndex < suggestions.Count)
            {
                while (suggestionIndex < suggestions.Count &&
                       suggestions[suggestionIndex].Post.AuthorUserId == state.LastSuggestedCreatorId)
                {
                    suggestionIndex++;
                }

                if (suggestionIndex < suggestions.Count)
                {
                    candidate = suggestions[suggestionIndex++];
                    state = state with
                    {
                        Suggestion = Position(candidate),
                        OrganicSinceSuggestion = 0,
                        LastSuggestedCreatorId = candidate.Post.AuthorUserId
                    };
                }
                else if (organicIndex < organic.Count)
                {
                    candidate = organic[organicIndex++];
                    state = state with
                    {
                        Organic = Position(candidate),
                        OrganicSinceSuggestion = Math.Min(options.OrganicItemsPerSuggestion, state.OrganicSinceSuggestion + 1)
                    };
                }
                else
                {
                    break;
                }
            }
            else if (organicIndex < organic.Count)
            {
                candidate = organic[organicIndex++];
                state = state with
                {
                    Organic = Position(candidate),
                    OrganicSinceSuggestion = following ? 0 :
                        Math.Min(options.OrganicItemsPerSuggestion, state.OrganicSinceSuggestion + 1)
                };
            }
            else
            {
                break;
            }

            selection.Add((candidate, state));
        }

        var visible = selection.Take(limit).ToList();
        return new FeedPageResponse(
            await BuildItemsAsync(visible.Select(row => row.Item).ToList(), viewerUserId, cancellationToken),
            selection.Count > limit ? protector.Protect(JsonSerializer.Serialize(visible[^1].Cursor)) : null,
            session.AsOfUtc);

        async Task AddWindowAsync(IQueryable<Post> query, int affinity)
        {
            organic.AddRange(await LoadWindowAsync(query, following ? 0 : affinity,
                session.Organic, session.AsOfUtc, false, cancellationToken));
        }

        async Task AddShareWindowAsync(IQueryable<PostShare> query, int affinity)
        {
            organic.AddRange(await LoadShareWindowAsync(query, following ? 0 : affinity,
                session.Organic, session.AsOfUtc, viewer, cancellationToken));
        }
    }

    private async Task<List<FeedCandidate>> LoadWindowAsync(
        IQueryable<Post> query, int affinity, FeedPosition? position, DateTimeOffset asOfUtc,
        bool suggested, CancellationToken cancellationToken)
    {
        var affinityTicks = (long)affinity * options.FreshnessHoursPerPoint * TimeSpan.TicksPerHour;
        if (position is not null)
        {
            // For one source, affinity is constant: convert the score frontier back into
            // a CreatedAt predicate so PostgreSQL can use the existing chronological indexes.
            var boundaryTicks = asOfUtc.Ticks + position.Score - affinityTicks;
            if (boundaryTicks < DateTimeOffset.MinValue.Ticks)
            {
                return [];
            }

            if (boundaryTicks <= DateTimeOffset.MaxValue.Ticks)
            {
                var boundary = new DateTimeOffset(boundaryTicks, TimeSpan.Zero);
                query = query.Where(post => post.CreatedAtUtc < boundary ||
                    post.CreatedAtUtc == boundary &&
                    (post.CreatedAtUtc < position.CreatedAtUtc ||
                     post.CreatedAtUtc == position.CreatedAtUtc && post.Id.CompareTo(position.Id) < 0));
            }
        }

        // Keyset filtering happens BEFORE the bounded window; later pages can therefore
        // traverse arbitrarily far beyond the first window without retaining a timeline.
        var posts = await query.OrderByDescending(post => post.CreatedAtUtc).ThenByDescending(post => post.Id)
            .Take(options.CandidateLimitPerSource).ToListAsync(cancellationToken);
        return posts.Select(post => new FeedCandidate(
            post,
            null,
            post.CreatedAtUtc,
            post.Id,
            affinityTicks - (asOfUtc.Ticks - post.CreatedAtUtc.Ticks),
            suggested,
            affinity)).ToList();
    }

    private async Task<List<FeedCandidate>> LoadShareWindowAsync(
        IQueryable<PostShare> shares,
        int affinity,
        FeedPosition? position,
        DateTimeOffset asOfUtc,
        PostViewerContext viewer,
        CancellationToken cancellationToken)
    {
        var affinityTicks = (long)affinity * options.FreshnessHoursPerPoint * TimeSpan.TicksPerHour;
        var candidates = new List<FeedCandidate>();
        var scanPosition = position;
        while (candidates.Count < options.CandidateLimitPerSource)
        {
            var window = shares;
            if (scanPosition is not null)
            {
                var boundaryTicks = asOfUtc.Ticks + scanPosition.Score - affinityTicks;
                if (boundaryTicks < DateTimeOffset.MinValue.Ticks)
                {
                    break;
                }

                var boundary = new DateTimeOffset(Math.Min(boundaryTicks, DateTimeOffset.MaxValue.Ticks), TimeSpan.Zero);
                window = window.Where(share => share.CreatedAtUtc < boundary ||
                    share.CreatedAtUtc == boundary && share.Id.CompareTo(scanPosition.Id) < 0);
            }

            var rows = await repository.LoadShareWindowAsync(window, options.CandidateLimitPerSource * 2, cancellationToken);
            if (rows.Count == 0)
            {
                break;
            }

            foreach (var row in rows)
            {
                scanPosition = new FeedPosition(
                    affinityTicks - (asOfUtc.Ticks - row.Share.CreatedAtUtc.Ticks),
                    row.Share.CreatedAtUtc,
                    row.Share.Id);
                if (!await postAccess.CanViewPostAsync(row.Post, viewer, cancellationToken))
                {
                    continue;
                }

                candidates.Add(new FeedCandidate(
                    row.Post,
                    row.Share,
                    row.Share.CreatedAtUtc,
                    row.Share.Id,
                    affinityTicks - (asOfUtc.Ticks - row.Share.CreatedAtUtc.Ticks),
                    false,
                    affinity));
                if (candidates.Count >= options.CandidateLimitPerSource)
                {
                    break;
                }
            }

            if (rows.Count < options.CandidateLimitPerSource * 2)
            {
                break;
            }
        }

        return candidates;
    }

    private FeedCursor DecodeCursor(string? value, IDataProtector protector)
    {
        var now = timeProvider.GetUtcNow();
        if (value is null)
        {
            // PostgreSQL timestamps have microsecond precision.
            return new FeedCursor(CursorVersion, now.AddTicks(-(now.Ticks % 10)), null, null, 0, null);
        }

        try
        {
            if (value.Length is < 1 or > 8192)
            {
                throw new FormatException("The feed cursor is invalid.");
            }

            var cursor = JsonSerializer.Deserialize<FeedCursor>(protector.Unprotect(value));
            if (cursor is null || cursor.Version != CursorVersion || cursor.AsOfUtc.Offset != TimeSpan.Zero ||
                cursor.AsOfUtc > now || cursor.AsOfUtc < DateTimeOffset.UnixEpoch ||
                cursor.OrganicSinceSuggestion < 0 || cursor.OrganicSinceSuggestion > options.OrganicItemsPerSuggestion ||
                cursor.Organic is null || !ValidPosition(cursor.Organic, cursor.AsOfUtc) ||
                cursor.Suggestion is not null && !ValidPosition(cursor.Suggestion, cursor.AsOfUtc))
            {
                throw new FormatException("The feed cursor is invalid.");
            }

            return cursor;
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException or ArgumentException)
        {
            throw new FormatException("The feed cursor is invalid or belongs to a different feed session.", exception);
        }
    }

    private static bool ValidPosition(FeedPosition position, DateTimeOffset asOfUtc) =>
        position.Id != Guid.Empty && position.CreatedAtUtc.Offset == TimeSpan.Zero &&
        position.CreatedAtUtc <= asOfUtc &&
        position.Score >= -DateTimeOffset.MaxValue.Ticks && position.Score <= DateTimeOffset.MaxValue.Ticks;

    private static FeedPosition Position(FeedCandidate candidate) =>
        new(candidate.Score, candidate.CreatedAtUtc, candidate.SortId);

    private static bool IsAfterPosition(FeedCandidate candidate, FeedPosition position) =>
        candidate.Score < position.Score ||
        candidate.Score == position.Score &&
        (candidate.CreatedAtUtc < position.CreatedAtUtc ||
         candidate.CreatedAtUtc == position.CreatedAtUtc && candidate.SortId.CompareTo(position.Id) < 0);

    private async Task<IReadOnlyList<FeedItemResponse>> BuildItemsAsync(
        IReadOnlyList<FeedCandidate> candidates, Guid viewerUserId, CancellationToken cancellationToken)
    {
        if (candidates.Count == 0)
        {
            return [];
        }

        var posts = candidates.Select(candidate => candidate.Post).DistinctBy(post => post.Id).ToList();
        var summaries = (await postResponses.LoadResponsesAsync(posts, viewerUserId, cancellationToken))
            .ToDictionary(post => post.Id);
        var postIds = posts.Select(post => post.Id).ToArray();
        var authorIds = candidates
            .SelectMany(candidate =>
            {
                if (candidate.Share is not null)
                {
                    return new[] { candidate.Share.SharingUserId };
                }

                return candidate.Post.ContainerType == PostContainerType.PAGE
                    ? Array.Empty<Guid>()
                    : new[] { candidate.Post.AuthorUserId };
            })
            .Distinct()
            .ToArray();
        var profiles = await repository.QueryProfiles(authorIds)
            .Select(profile => new { profile.UserId, Username = profile.User.UserName, profile.DisplayName, profile.AvatarMediaId })
            .ToDictionaryAsync(profile => profile.UserId, cancellationToken);
        var groupIds = candidates.SelectMany(candidate =>
            (candidate.Post.ContainerType == PostContainerType.GROUP
                ? new[] { candidate.Post.ContainerId }
                : Array.Empty<Guid>())
            .Concat(candidate.Share?.DestinationType == PostShareDestinationType.GROUP
                ? new[] { candidate.Share.DestinationId }
                : Array.Empty<Guid>()))
            .Distinct()
            .ToArray();
        var groups = await repository.QueryGroups(groupIds)
            .Select(group => new { group.Id, group.Name, group.Privacy })
            .ToDictionaryAsync(group => group.Id, cancellationToken);
        var destinationPageIds = candidates
            .Where(candidate => candidate.Share?.DestinationType == PostShareDestinationType.PAGE)
            .Select(candidate => candidate.Share!.DestinationId)
            .Distinct()
            .ToArray();
        var destinationPages = destinationPageIds.Length == 0
            ? new Dictionary<Guid, PageDestinationIdentity>()
            : await repository.QueryDestinationPages(destinationPageIds)
                .Select(page => new PageDestinationIdentity(page.Id, page.Username, page.Name, page.AvatarMediaId))
                .ToDictionaryAsync(page => page.Id, cancellationToken);
        var media = await repository.LoadReadyMediaAsync(postIds, cancellationToken);
        var mediaByPost = media.ToLookup(row => row.PostId, row => row.Asset);
        var results = new List<FeedItemResponse>();
        foreach (var candidate in candidates)
        {
            var post = candidate.Post;
            var summary = summaries[post.Id];
            var profile = profiles.GetValueOrDefault(post.AuthorUserId);
            PostDisplayIdentityResponse displayAuthor;
            FeedContainerResponse container;
            if (post.ContainerType == PostContainerType.PAGE)
            {
                // Fail closed if the Page disappeared between candidate and DTO queries.
                if (summary.DisplayAuthor is not { Type: "page" } pageAuthor) continue;
                displayAuthor = pageAuthor;
                container = new(post.ContainerId, pageAuthor.Name, pageAuthor.Username, null);
            }
            else
            {
                var username = PublicProfileHandle.From(profile?.Username ?? string.Empty);
                var displayName = PublicProfileHandle.From(profile?.DisplayName ?? string.Empty);
                displayAuthor = new("user", post.AuthorUserId, username,
                    string.IsNullOrWhiteSpace(displayName) ? (string.IsNullOrWhiteSpace(username) ? "Người dùng" : username) : displayName,
                    UserProfileRoutes.AvatarUrl(post.AuthorUserId, profile?.AvatarMediaId));
                if (post.ContainerType == PostContainerType.GROUP)
                {
                    var group = groups.GetValueOrDefault(post.ContainerId);
                    if (group is null) continue;
                    container = new(group.Id, group.Name, null, group.Privacy.ToString().ToLowerInvariant());
                }
                else
                {
                    container = new(post.ContainerId, displayAuthor.Name, username, summary.Privacy);
                }
            }

            var assets = mediaByPost[post.Id].ToList();
            ReelVideoResponse? video = null;
            if (post.PostType == PostType.REEL)
            {
                var asset = assets.FirstOrDefault(asset => asset.MediaType == MediaType.VIDEO &&
                    asset.ProcessedObjectKey != null && asset.PosterObjectKey != null &&
                    asset.DurationMs != null && asset.Width != null && asset.Height != null);
                if (asset is null) continue;
                video = new(asset.Id, asset.DurationMs!.Value, asset.Width!.Value, asset.Height!.Value,
                    "video/mp4", $"/api/reels/{post.Id}/video/access", $"/api/reels/{post.Id}/poster/access");
            }

            var itemId = post.Id;
            var content = post.Content;
            var createdAtUtc = post.CreatedAtUtc;
            var updatedAtUtc = post.UpdatedAtUtc;
            var contentType = post.PostType == PostType.REEL ? "reel" : "standardPost";
            var containerType = post.ContainerType.ToString().ToLowerInvariant();
            var author = FeedMapper.ToAuthorResponse(displayAuthor, post.ContainerType == PostContainerType.PAGE ? null : post.AuthorUserId);
            FeedShareResponse? shareResponse = null;
            if (candidate.Share is { } share)
            {
                var actorProfile = profiles.GetValueOrDefault(share.SharingUserId);
                var actorUsername = PublicProfileHandle.From(actorProfile?.Username ?? string.Empty);
                var actorDisplayName = PublicProfileHandle.From(actorProfile?.DisplayName ?? string.Empty);
                var actor = new FeedAuthorResponse(
                    share.SharingUserId,
                    actorUsername,
                    string.IsNullOrWhiteSpace(actorDisplayName)
                        ? (string.IsNullOrWhiteSpace(actorUsername) ? "Người dùng" : actorUsername)
                        : actorDisplayName,
                    UserProfileRoutes.AvatarUrl(share.SharingUserId, actorProfile?.AvatarMediaId));
                switch (share.DestinationType)
                {
                    case PostShareDestinationType.PROFILE:
                        displayAuthor = new PostDisplayIdentityResponse(
                            "user", share.SharingUserId, actor.Username, actor.DisplayName, actor.AvatarUrl);
                        container = new(share.DestinationId, actor.DisplayName, actor.Username, "public");
                        author = actor;
                        break;
                    case PostShareDestinationType.GROUP:
                        var group = groups.GetValueOrDefault(share.DestinationId);
                        if (group is null) continue;
                        displayAuthor = new PostDisplayIdentityResponse(
                            "user", share.SharingUserId, actor.Username, actor.DisplayName, actor.AvatarUrl);
                        container = new(group.Id, group.Name, null, group.Privacy.ToString().ToLowerInvariant());
                        author = actor;
                        break;
                    case PostShareDestinationType.PAGE:
                        var page = destinationPages.GetValueOrDefault(share.DestinationId);
                        if (page is null) continue;
                        displayAuthor = new PostDisplayIdentityResponse(
                            "page", page.Id, page.Username, page.Name,
                            page.AvatarMediaId is null ? null : $"/api/pages/{page.Id}/avatar");
                        container = new(page.Id, page.Name, page.Username, null);
                        author = new FeedAuthorResponse(null, page.Username, page.Name, displayAuthor.AvatarUrl);
                        actor = author;
                        break;
                    default:
                        continue;
                }

                shareResponse = FeedMapper.ToShareResponse(
                    share,
                    actor,
                    summary.DisplayAuthor ?? new PostDisplayIdentityResponse(
                            "user", post.AuthorUserId,
                            PublicProfileHandle.From(profile?.Username ?? string.Empty),
                            PublicProfileHandle.From(profile?.DisplayName ?? string.Empty) is { Length: > 0 } originalDisplayName
                                ? originalDisplayName
                                : PublicProfileHandle.From(profile?.Username ?? string.Empty) is { Length: > 0 } originalUsername
                                    ? originalUsername
                                    : "Người dùng",
                            UserProfileRoutes.AvatarUrl(post.AuthorUserId, profile?.AvatarMediaId)),
                    summary);
                itemId = share.Id;
                content = share.Caption ?? string.Empty;
                createdAtUtc = share.CreatedAtUtc;
                updatedAtUtc = null;
                contentType = "share";
                containerType = share.DestinationType.ToString().ToLowerInvariant();
                video = null;
                assets = [];
            }

            results.Add(FeedMapper.ToItemResponse(summary, itemId, content, createdAtUtc, updatedAtUtc,
                author,
                assets.Select(asset => asset.Id).ToList(),
                assets.Select(FeedMapper.ToMediaResponse).ToList(),
                summary.ReactionCounts.Values.Sum(),
                contentType, containerType,
                container, displayAuthor, video, candidate.IsSuggested, summary.Mentions ?? [], shareResponse,
                candidate.IsSuggested ? "Suggested for you" : null,
                contentType == "standardPost" ? summary.TextBackground : null));
        }

        return results;
    }

    private sealed record PageDestinationIdentity(Guid Id, string Username, string Name, Guid? AvatarMediaId);
    private sealed record FeedPosition(long Score, DateTimeOffset CreatedAtUtc, Guid Id);
    private sealed record FeedCursor(int Version, DateTimeOffset AsOfUtc, FeedPosition? Organic,
        FeedPosition? Suggestion, int OrganicSinceSuggestion, Guid? LastSuggestedCreatorId);
}
