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
using Fookbase.Api.Modules.Reels.DTOs.Responses;
using Fookbase.Api.Modules.Reels.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;
using PublicProfileHandle = Fookbase.Api.Modules.Users.Common.PublicProfileHandle;
using UserProfileRoutes = Fookbase.Api.Modules.Users.Common.UserProfileRoutes;

namespace Fookbase.Api.Modules.Reels.Services;

public sealed class ReelsService(
    ReelsRepository repository,
    IRepository<PostMedia> postMediaRepository,
    FookbaseUnitOfWork unitOfWork,
    RelationshipQueryService relationshipQueries,
    MediaService mediaService,
    MediaReadService mediaRead,
    PostMetadataService postMetadataService,
    TimeProvider timeProvider)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 50;

    public async Task<ApplicationResult<ReelResponse>> CreateAsync(
        Guid actorUserId,
        string? caption,
        string privacy,
        Guid videoMediaId,
        CancellationToken cancellationToken = default)
    {
        var normalizedCaption = caption?.Trim() ?? string.Empty;
        EnumText.TryParse(privacy, true, out PostPrivacy parsedPrivacy);

        var mediaValidation = await mediaService.ValidateReelVideoAsync(
            actorUserId, videoMediaId, cancellationToken);
        if (!mediaValidation.Succeeded)
        {
            return ApplicationResult<ReelResponse>.Failure(mediaValidation.Error!);
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var post = new Post(
                Guid.NewGuid(), actorUserId, normalizedCaption, parsedPrivacy, timeProvider.GetUtcNow(), postType: PostType.REEL);
            await repository.InsertAsync(post, cancellationToken: cancellationToken);
            await postMediaRepository.InsertAsync(
                new PostMedia(post.Id, videoMediaId, 0), cancellationToken: cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await postMetadataService.SynchronizeAsync(post.Id, actorUserId, cancellationToken);

            await transaction.CommitAsync(cancellationToken);
            return ApplicationResult<ReelResponse>.Success(
                (await LoadResponsesAsync([post], actorUserId, cancellationToken))[0]);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }

    public async Task<ApplicationResult<ReelResponse>> GetAsync(
        Guid? viewerUserId,
        Guid reelId,
        CancellationToken cancellationToken = default)
    {
        var viewer = await CreateViewerContextAsync(viewerUserId, cancellationToken);
        var reel = await repository.ApplyReadyMedia(repository.QueryPosts())
            .SingleOrDefaultAsync(
            post => post.Id == reelId && post.PostType == PostType.REEL &&
                    post.ContainerType == PostContainerType.PROFILE && post.DeletedAtUtc == null,
            cancellationToken);
        if (reel is null || !PostVisibility.CanDirectlyAccess(reel, viewer))
        {
            return NotFound<ReelResponse>();
        }

        return ApplicationResult<ReelResponse>.Success(
            (await LoadResponsesAsync([reel], viewerUserId, cancellationToken))[0]);
    }

    public async Task<ApplicationResult<ReelPageResponse>> GetFeedAsync(
        Guid viewerUserId,
        string? mode,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var following = string.Equals(mode, "following", StringComparison.OrdinalIgnoreCase);

        ReelCursor? cursor;
        try
        {
            cursor = string.IsNullOrWhiteSpace(cursorValue) ? null : DecodeCursor(cursorValue);
        }
        catch (FormatException)
        {
            return Validation<ReelPageResponse>("invalid_reel_cursor", "The reel cursor is invalid.");
        }

        var viewer = await CreateRequiredViewerContextAsync(viewerUserId, cancellationToken);
        var query = repository.ApplyReadyMedia(PostVisibility.ApplyDirectAccess(repository.QueryPosts(), viewer))
            .Where(post => post.PostType == PostType.REEL);
        if (following)
        {
            var followingUserIds = repository.QueryFollowingUserIds(viewerUserId);
            query = query.Where(post => followingUserIds.Contains(post.AuthorUserId));
        }
        List<Post> reels;
        string? nextCursor;
        if (!following)
        {
            var followedAuthorIds = repository.QueryFollowedAuthorIds(viewerUserId);
            var reactedReelIds = repository.QueryReactedReelIds(viewerUserId);
            var commentedReelIds = repository.QueryCommentedReelIds(viewerUserId);
            var completedReelIds = repository.QueryCompletedReelIds(viewerUserId);
            var viewedReelIds = repository.QueryViewedReelIds(viewerUserId);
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
        return ApplicationResult<ReelPageResponse>.Success(new ReelPageResponse(
            await LoadResponsesAsync(reels, viewerUserId, cancellationToken),
            nextCursor));
    }

    public async Task<ApplicationResult<ReelMediaAccessResponse>> GetMediaAccessAsync(
        Guid viewerUserId,
        Guid reelId,
        bool poster,
        CancellationToken cancellationToken = default)
    {
        var viewer = await CreateRequiredViewerContextAsync(viewerUserId, cancellationToken);
        var reel = await repository.FindActiveReelAsync(reelId, cancellationToken);
        if (reel is null || !PostVisibility.CanDirectlyAccess(reel, viewer))
        {
            return NotFound<ReelMediaAccessResponse>();
        }

        var videoMediaId = await GetReadyVideoMediaIdAsync(reelId, cancellationToken);
        if (videoMediaId is null)
        {
            return NotFound<ReelMediaAccessResponse>();
        }

        var access = poster
            ? await mediaRead.CreatePosterReadUrlAsync(videoMediaId.Value, cancellationToken)
            : await mediaRead.CreateReadUrlAsync(videoMediaId.Value, cancellationToken);
        if (!access.Succeeded)
        {
            return NotFound<ReelMediaAccessResponse>();
        }

        return ApplicationResult<ReelMediaAccessResponse>.Success(ReelsMapper.ToMediaAccessResponse(access.Value!));
    }

    public async Task<ApplicationResult> RecordViewAsync(
        Guid viewerUserId,
        Guid reelId,
        int watchDurationMs,
        bool completed,
        bool replayed,
        CancellationToken cancellationToken = default)
    {
        var viewer = await CreateRequiredViewerContextAsync(viewerUserId, cancellationToken);
        var reel = await repository.FindActiveReelAsync(reelId, cancellationToken);
        if (reel is null || !PostVisibility.CanDirectlyAccess(reel, viewer))
        {
            return NotFound();
        }

        var video = await GetReadyVideoAsync(reelId, cancellationToken);
        if (video is null)
        {
            return NotFound();
        }

        if (watchDurationMs > video.DurationMs)
        {
            return Validation("invalid_watch_duration",
                "Watch duration cannot exceed the reel duration.");
        }

        repository.AddReelView(new ReelView(
            Guid.NewGuid(),
            reelId,
            viewerUserId,
            watchDurationMs,
            completed,
            replayed,
            timeProvider.GetUtcNow()));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult.Success();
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
        var mediaRows = await repository.LoadReadyMediaAsync(reelIds, cancellationToken);
        var profiles = await repository.QueryProfiles(authorIds)
            .Select(profile => new AuthorProfile(
                profile.UserId,
                profile.DisplayName,
                profile.AvatarMediaId))
            .ToDictionaryAsync(profile => profile.UserId, cancellationToken);
        var users = await repository.QueryUsers(authorIds)
            .Select(user => new AuthorUser(user.Id, user.UserName))
            .ToDictionaryAsync(user => user.UserId, cancellationToken);
        var commentCounts = await repository.LoadCommentCountsAsync(reelIds, cancellationToken);
        var reactions = await repository.QueryReactions(reelIds)
            .GroupBy(reaction => new { reaction.PostId, reaction.Type })
            .Select(group => new ReactionRow(group.Key.PostId, group.Key.Type, group.Count()))
            .ToListAsync(cancellationToken);
        var viewerReactions = viewerUserId is null
            ? []
            : await repository.LoadViewerReactionsAsync(reelIds, viewerUserId.Value, cancellationToken);
        var savedReelIds = viewerUserId is null
            ? new HashSet<Guid>()
            : (await repository.LoadSavedReelIdsAsync(viewerUserId.Value, reelIds, cancellationToken))
                .ToHashSet();
        var followedAuthorIds = viewerUserId is null
            ? new HashSet<Guid>()
            : (await repository.LoadFollowedAuthorIdsAsync(viewerUserId.Value, authorIds, cancellationToken))
                .ToHashSet();
        var mentionRows = await repository.QueryMentionRows(reelIds)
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
        var viewCounts = await repository.QueryViewCounts(reelIds)
            .Select(group => new ViewCountRow(group.Key, group.LongCount(), group.LongCount(view => view.Completed)))
            .ToDictionaryAsync(row => row.ReelPostId, cancellationToken);

        return reels.Select(reel =>
        {
            var media = mediaRows[reel.Id];
            var profile = profiles.GetValueOrDefault(reel.AuthorUserId);
            var user = users.GetValueOrDefault(reel.AuthorUserId);
            var username = PublicProfileHandle.From(user?.Username);
            var displayName = profile?.DisplayName ?? (string.IsNullOrWhiteSpace(username) ? "Người dùng" : username);
            var reactionCounts = reactions
                .Where(reaction => reaction.PostId == reel.Id)
                .ToDictionary(
                    reaction => reaction.Type.ToString().ToLowerInvariant(),
                    reaction => reaction.Count);
            var views = viewCounts.GetValueOrDefault(reel.Id);
            return ReelsMapper.ToReelResponse(
                reel,
                new ReelAuthorResponse(
                    reel.AuthorUserId,
                    username,
                    displayName,
                    UserProfileRoutes.AvatarUrl(reel.AuthorUserId, profile?.AvatarMediaId)),
                ReelsMapper.ToVideoResponse(
                    media,
                    "video/mp4",
                    "/api/reels/" + reel.Id + "/video/access",
                    "/api/reels/" + reel.Id + "/poster/access"),
                commentCounts.GetValueOrDefault(reel.Id),
                reactionCounts.Values.Sum(),
                reactionCounts,
                viewerReactions.GetValueOrDefault(reel.Id),
                views?.ViewCount ?? 0,
                views?.CompletionCount ?? 0,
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
        await repository.LoadReadyVideoMediaIdAsync(reelId, cancellationToken);

    private async Task<MediaAsset?> GetReadyVideoAsync(Guid reelId, CancellationToken cancellationToken) =>
        await repository.FindReadyVideoAssetAsync(reelId, cancellationToken);

    private async Task<PostViewerContext?> CreateViewerContextAsync(
        Guid? viewerUserId,
        CancellationToken cancellationToken) =>
        viewerUserId is null ? null : await CreateRequiredViewerContextAsync(viewerUserId.Value, cancellationToken);

    private async Task<PostViewerContext> CreateRequiredViewerContextAsync(
        Guid viewerUserId,
        CancellationToken cancellationToken)
    {
        var relationships = await relationshipQueries.GetAccessSnapshotAsync(viewerUserId, cancellationToken);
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
                throw new FormatException("The reel cursor is invalid.");
            }

            return new ReelCursor(score, new DateTimeOffset(new DateTime(ticks, DateTimeKind.Utc)), id);
        }
        catch (ArgumentException exception)
        {
            throw new FormatException("The reel cursor is invalid.", exception);
        }
    }

    private static ApplicationResult<T> Validation<T>(string code, string message) =>
        ApplicationResult<T>.Failure(new ApplicationError(code, message, ApplicationErrorType.VALIDATION));

    private static ApplicationResult Validation(string code, string message) =>
        ApplicationResult.Failure(new ApplicationError(code, message, ApplicationErrorType.VALIDATION));

    private static ApplicationResult<T> NotFound<T>() =>
        ApplicationResult<T>.Failure(new ApplicationError(
            "reel_not_found", "The reel was not found.", ApplicationErrorType.NOT_FOUND));

    private static ApplicationResult NotFound() =>
        ApplicationResult.Failure(new ApplicationError(
            "reel_not_found", "The reel was not found.", ApplicationErrorType.NOT_FOUND));

    private sealed record ReelCursor(int Score, DateTimeOffset CreatedAtUtc, Guid Id);
    private sealed record AuthorProfile(Guid UserId, string DisplayName, Guid? AvatarMediaId);
    private sealed record AuthorUser(Guid UserId, string? Username);
    private sealed record ReactionRow(Guid PostId, ReactionType Type, int Count);
    private sealed record ViewCountRow(Guid ReelPostId, long ViewCount, long CompletionCount);
}
