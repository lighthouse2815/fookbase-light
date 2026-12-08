using Fookbase.Api.Modules.Posts.Mappers;
using Fookbase.Api.Modules.Reels.Mappers;
using Fookbase.Api.Modules.Reels.Repositories;
using Microsoft.AspNetCore.WebUtilities;
using System.Globalization;
using System.Text;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Repositories;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Modules.Reels.DTOs.Requests;
using Fookbase.Api.Modules.Reels.DTOs.Responses;
using Fookbase.Api.Modules.Reels.Entities;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;
using ProfileImageUrls = Fookbase.Api.Modules.Profile.Common.ProfileImageUrls;

namespace Fookbase.Api.Modules.Reels.Services;

public sealed class ReelsService(
    ReelsRepository reelsRepository,
    PostsRepository postsRepository,
    UserProfileRepository userProfileRepository,
    IRepository<PostMedia> postMediaRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    UserBlockService userBlockService,
    MediaService mediaService,
    MediaReadService mediaReadService,
    PostMetadataService postMetadataService)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 50;

    public async Task<ReelResponse> CreateAsync(
        Guid actorUserId,
        CreateReelRequest request,
        CancellationToken cancellationToken = default)
    {
        var caption = request.Caption;
        var privacy = request.Privacy;
        var videoMediaId = request.VideoMediaId;

        var normalizedCaption = caption?.Trim() ?? string.Empty;
        EnumText.TryParse(privacy, true, out PostPrivacy parsedPrivacy);

        await mediaService.ValidateReelVideoAsync(actorUserId, videoMediaId, cancellationToken);

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var post = new Post(
                Guid.NewGuid(), actorUserId, normalizedCaption, parsedPrivacy, DateTimeOffset.UtcNow, postType: PostType.REEL);
            await reelsRepository.InsertAsync(post, cancellationToken: cancellationToken);
            await postMediaRepository.InsertAsync(
                new PostMedia(post.Id, videoMediaId, 0), cancellationToken: cancellationToken);
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            await postMetadataService.SynchronizeAsync(post.Id, actorUserId, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return (await LoadResponsesAsync([post], actorUserId, cancellationToken))[0];
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<ReelResponse> GetAsync(
        Guid? viewerUserId,
        Guid reelId,
        CancellationToken cancellationToken = default)
    {
        var viewer = await CreateViewerContextAsync(viewerUserId, cancellationToken);
        var reel = await reelsRepository.ApplyReadyMedia(reelsRepository.QueryPosts())
            .SingleOrDefaultAsync(
            post => post.Id == reelId && post.PostType == PostType.REEL &&
                    post.ContainerType == PostContainerType.PROFILE && post.DeletedAtUtc == null,
            cancellationToken);
        if (reel is null || !PostVisibility.CanDirectlyAccess(reel, viewer))
        {
            throw new BusinessException(ErrorCode.REEL_NOT_FOUND);
        }

        return (await LoadResponsesAsync([reel], viewerUserId, cancellationToken))[0];
    }

    public async Task<ReelPageResponse> GetFeedAsync(
        Guid viewerUserId,
        ReelFeedRequest request,
        CancellationToken cancellationToken = default)
    {
        var mode = request.Mode;
        var cursorValue = request.Cursor;
        var limit = request.Limit;

        var following = string.Equals(mode, "following", StringComparison.OrdinalIgnoreCase);

        var cursor = string.IsNullOrWhiteSpace(cursorValue) ? null : DecodeCursor(cursorValue);

        var viewer = await CreateRequiredViewerContextAsync(viewerUserId, cancellationToken);
        var query = reelsRepository.ApplyReadyMedia(PostVisibility.ApplyDirectAccess(reelsRepository.QueryPosts(), viewer))
            .Where(post => post.PostType == PostType.REEL);
        if (following)
        {
            var followingUserIds = reelsRepository.QueryFollowingUserIds(viewerUserId);
            query = query.Where(post => followingUserIds.Contains(post.AuthorUserId));
        }
        List<Post> reels;
        string? nextCursor;
        if (!following)
        {
            var followedAuthorIds = reelsRepository.QueryFollowedAuthorIds(viewerUserId);
            var reactedReelIds = reelsRepository.QueryReactedReelIds(viewerUserId);
            var commentedReelIds = reelsRepository.QueryCommentedReelIds(viewerUserId);
            var completedReelIds = reelsRepository.QueryCompletedReelIds(viewerUserId);
            var viewedReelIds = reelsRepository.QueryViewedReelIds(viewerUserId);
            var ranked = query.Select(reel => new
            {
                Reel = reel,
                Score = (followedAuthorIds.Contains(reel.AuthorUserId) ? 100 : 0) +
                    (reactedReelIds.Contains(reel.Id) ? 40 : 0) +
                    (commentedReelIds.Contains(reel.Id) ? 25 : 0) -
                    (completedReelIds.Contains(reel.Id) ? 80 : 0) -
                    (viewedReelIds.Contains(reel.Id) ? 15 : 0),
            });
            if (cursor is not null)
            {
                ranked = ranked.Where(item =>
                    item.Score < cursor.Score ||
                    (item.Score == cursor.Score &&
                     (item.Reel.CreatedAtUtc < cursor.CreatedAtUtc ||
                      (item.Reel.CreatedAtUtc == cursor.CreatedAtUtc && item.Reel.Id.CompareTo(cursor.Id) < 0))));
            }

            var candidates = await ranked
                .OrderByDescending(item => item.Score)
                .ThenByDescending(item => item.Reel.CreatedAtUtc)
                .ThenByDescending(item => item.Reel.Id)
                .Take(limit + 1)
                .ToListAsync(cancellationToken);
            var page = candidates.Take(limit).ToList();
            reels = page.Select(item => item.Reel).ToList();
            nextCursor = candidates.Count > limit
                ? EncodeCursor(page[^1].Score, page[^1].Reel)
                : null;
        }
        else
        {
            if (cursor is not null)
            {
                query = query.Where(post =>
                    post.CreatedAtUtc < cursor.CreatedAtUtc ||
                    (post.CreatedAtUtc == cursor.CreatedAtUtc && post.Id.CompareTo(cursor.Id) < 0));
            }

            var candidates = await query
                .OrderByDescending(post => post.CreatedAtUtc)
                .ThenByDescending(post => post.Id)
                .Take(limit + 1)
                .ToListAsync(cancellationToken);
            reels = candidates.Take(limit).ToList();
            nextCursor = candidates.Count > limit ? EncodeCursor(0, reels[^1]) : null;
        }
        return new ReelPageResponse(
            await LoadResponsesAsync(reels, viewerUserId, cancellationToken),
            nextCursor);
    }

    public async Task<ReelMediaAccessResponse> GetMediaAccessAsync(
        Guid viewerUserId,
        Guid reelId,
        bool poster,
        CancellationToken cancellationToken = default)
    {
        var viewer = await CreateRequiredViewerContextAsync(viewerUserId, cancellationToken);
        var reel = await reelsRepository.FindActiveReelAsync(reelId, cancellationToken);
        if (reel is null || !PostVisibility.CanDirectlyAccess(reel, viewer))
        {
            throw new BusinessException(ErrorCode.REEL_NOT_FOUND);
        }

        var videoMediaId = await GetReadyVideoMediaIdAsync(reelId, cancellationToken);
        if (videoMediaId is null)
        {
            throw new BusinessException(ErrorCode.REEL_NOT_FOUND);
        }

        var access = poster
            ? await mediaReadService.FindPosterReadUrlAsync(videoMediaId.Value, cancellationToken)
            : await mediaReadService.FindReadUrlAsync(videoMediaId.Value, cancellationToken);
        if (access is null)
        {
            throw new BusinessException(ErrorCode.REEL_NOT_FOUND);
        }

        return ReelsMapper.ToMediaAccessResponse(access);
    }

    public async Task RecordViewAsync(
        Guid viewerUserId,
        Guid reelId,
        CreateReelViewRequest request,
        CancellationToken cancellationToken = default)
    {
        var watchDurationMs = request.WatchDurationMs;
        var completed = request.Completed;
        var replayed = request.Replayed;

        var viewer = await CreateRequiredViewerContextAsync(viewerUserId, cancellationToken);
        var reel = await reelsRepository.FindActiveReelAsync(reelId, cancellationToken);
        if (reel is null || !PostVisibility.CanDirectlyAccess(reel, viewer))
        {
            throw new BusinessException(ErrorCode.REEL_NOT_FOUND);
        }

        var video = await GetReadyVideoAsync(reelId, cancellationToken);
        if (video is null)
        {
            throw new BusinessException(ErrorCode.REEL_NOT_FOUND);
        }

        if (watchDurationMs > video.DurationMs)
        {
            throw new BusinessException(ErrorCode.INVALID_WATCH_DURATION);
        }

        reelsRepository.AddReelView(new ReelView(
            Guid.NewGuid(),
            reelId,
            viewerUserId,
            watchDurationMs,
            completed,
            replayed,
            DateTimeOffset.UtcNow));
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    private async Task<IReadOnlyList<ReelResponse>> LoadResponsesAsync(
        IReadOnlyList<Post> reels,
        Guid? viewerUserId,
        CancellationToken cancellationToken)
    {
        if (reels.Count == 0)
        {
            return [];
        }

        var reelIds = reels.Select(reel => reel.Id).ToArray();
        var authorIds = reels.Select(reel => reel.AuthorUserId).Distinct().ToArray();
        var mediaRows = await reelsRepository.LoadReadyMediaAsync(reelIds, cancellationToken);
        var authors = await userProfileRepository.LoadAuthorIdentitiesAsync(authorIds, cancellationToken);
        var statsByPost = await postsRepository.LoadStatsAsync(reelIds, cancellationToken);
        var viewerReactions = viewerUserId is null
            ? []
            : await reelsRepository.LoadViewerReactionsAsync(reelIds, viewerUserId.Value, cancellationToken);
        var savedReelIds = viewerUserId is null
            ? new HashSet<Guid>()
            : (await reelsRepository.LoadSavedReelIdsAsync(viewerUserId.Value, reelIds, cancellationToken))
                .ToHashSet();
        var followedAuthorIds = viewerUserId is null
            ? new HashSet<Guid>()
            : (await reelsRepository.LoadFollowedAuthorIdsAsync(viewerUserId.Value, authorIds, cancellationToken))
                .ToHashSet();
        var mentionRows = await reelsRepository.QueryMentionRows(reelIds)
            .Select(mention => new ContentMentionRow(
                mention.PostId,
                mention.MentionedUserId,
                mention.StartIndex,
                mention.Length))
            .ToListAsync(cancellationToken);
        var mentionedUserIds = mentionRows.Select(mention => mention.UserId).Distinct().ToArray();
        var mentionedProfiles = mentionedUserIds.Length == 0
            ? new Dictionary<Guid, string>()
            : await reelsRepository.LoadMentionedProfilesAsync(mentionedUserIds, cancellationToken);
        return reels.Select(reel =>
        {
            var media = mediaRows[reel.Id];
            var profile = authors.GetValueOrDefault(reel.AuthorUserId);
            var stats = statsByPost.GetValueOrDefault(reel.Id);
            var reactionCounts = stats?.GetReactionCounts() ?? [];
            return ReelsMapper.ToReelResponse(
                reel,
                new ReelAuthorResponse(
                    reel.AuthorUserId,
                    string.Empty,
                    profile?.DisplayName ?? "Người dùng",
                    profile?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar()),
                ReelsMapper.ToVideoResponse(
                    media,
                    "video/mp4",
                    "/api/reels/" + reel.Id + "/video/access",
                    "/api/reels/" + reel.Id + "/poster/access"),
                stats?.CommentCount ?? 0,
                reactionCounts.Values.Sum(),
                reactionCounts,
                viewerReactions.GetValueOrDefault(reel.Id),
                stats?.ViewCount ?? 0,
                stats?.CompletionCount ?? 0,
                savedReelIds.Contains(reel.Id),
                followedAuthorIds.Contains(reel.AuthorUserId),
                mentionRows
                    .Where(mention => mention.SourceId == reel.Id && mentionedProfiles.ContainsKey(mention.UserId))
                    .OrderBy(mention => mention.StartIndex)
                    .Select(mention => PostsMapper.ToMentionResponse(mention, mentionedProfiles[mention.UserId]))
                    .ToList());
        }).ToList();
    }

    private async Task<Guid?> GetReadyVideoMediaIdAsync(Guid reelId, CancellationToken cancellationToken) =>
        await reelsRepository.LoadReadyVideoMediaIdAsync(reelId, cancellationToken);

    private async Task<MediaAsset?> GetReadyVideoAsync(Guid reelId, CancellationToken cancellationToken) =>
        await reelsRepository.FindReadyVideoAssetAsync(reelId, cancellationToken);

    private async Task<PostViewerContext?> CreateViewerContextAsync(
        Guid? viewerUserId,
        CancellationToken cancellationToken) =>
        viewerUserId is null ? null : await CreateRequiredViewerContextAsync(viewerUserId.Value, cancellationToken);

    private async Task<PostViewerContext> CreateRequiredViewerContextAsync(
        Guid viewerUserId,
        CancellationToken cancellationToken)
    {
        var relationships = await userBlockService.GetAccessSnapshotAsync(viewerUserId, cancellationToken);
        return new PostViewerContext(
            viewerUserId,
            relationships.FriendUserIds,
            relationships.BlockedUserIds);
    }

    private static string EncodeCursor(int score, Post reel)
    {
        var payload = score.ToString(CultureInfo.InvariantCulture) + ":" +
            reel.CreatedAtUtc.UtcDateTime.Ticks.ToString(CultureInfo.InvariantCulture) + ":" +
            reel.Id.ToString("N");
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
    }

    private static ReelCursor DecodeCursor(string value)
    {
        try
        {
            var parts = Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(value)).Split(':', 3);
            var isLegacyCursor = parts.Length == 2;
            if ((!isLegacyCursor && parts.Length != 3) ||
                !int.TryParse(isLegacyCursor ? "0" : parts[0], CultureInfo.InvariantCulture, out var score) ||
                !long.TryParse(isLegacyCursor ? parts[0] : parts[1], CultureInfo.InvariantCulture, out var ticks) ||
                !Guid.TryParseExact(isLegacyCursor ? parts[1] : parts[2], "N", out var id))
            {
                throw new BusinessException(ErrorCode.INVALID_REEL_CURSOR);
            }

            return new ReelCursor(score, new DateTimeOffset(new DateTime(ticks, DateTimeKind.Utc)), id);
        }
        catch (Exception exception) when (exception is FormatException or ArgumentException)
        {
            throw new BusinessException(ErrorCode.INVALID_REEL_CURSOR);
        }
    }

    private sealed record ReelCursor(int Score, DateTimeOffset CreatedAtUtc, Guid Id);
}
