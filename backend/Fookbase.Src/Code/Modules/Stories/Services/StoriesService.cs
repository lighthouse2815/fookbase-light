using System.Text;
using System.Text.Json;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Messages.DTOs.Responses;
using Fookbase.Api.Modules.Messages.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Modules.Stories.Config;
using Fookbase.Api.Modules.Stories.DTOs.Requests;
using Fookbase.Api.Modules.Stories.DTOs.Responses;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Stories.Mappers;
using Fookbase.Api.Modules.Stories.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Stories.Services;

public sealed class StoriesService(
    StoriesRepository storiesRepository,
    UserProfileRepository userProfileRepository,
    StoryViewsRepository storyViewsRepository,
    StoryReactionsRepository storyReactionsRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    UserBlockService userBlockService,
    MediaService mediaService,
    MediaReadService mediaReadService,
    MessagesService messagesService,
    StoriesOptions storiesOptions,
    TimeProvider timeProvider)
{
    public const int DefaultPageSize = 30;
    public const int MaximumPageSize = 100;

    public async Task<StoryResponse> CreateAsync(
        Guid actorUserId,
        CreateStoryRequest request,
        CancellationToken cancellationToken = default)
    {
        var mediaId = request.MediaId;
        var caption = request.Caption;
        var privacy = request.Privacy;

        if (caption?.Trim().Length > 2_200)
        {
            throw new BusinessException(ErrorCode.INVALID_STORY_CAPTION);
        }

        if (!TryParsePrivacy(privacy, out var parsedPrivacy))
        {
            throw new BusinessException(ErrorCode.INVALID_STORY_PRIVACY);
        }

        await mediaService.ValidateStoryMediaAsync(actorUserId, mediaId, cancellationToken);

        var now = timeProvider.GetUtcNow();
        var story = new Story(
            Guid.NewGuid(), actorUserId, mediaId, caption, parsedPrivacy, now,
            now.AddHours(storiesOptions.LifetimeHours));
        await storiesRepository.InsertAsync(story, cancellationToken: cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return (await LoadResponsesAsync([story], actorUserId, cancellationToken))[0];
    }

    public async Task<StoryTrayResponse> GetActiveTrayAsync(
        Guid viewerUserId,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var access = await CreateAccessContextAsync(viewerUserId, cancellationToken);
        var authorIds = access.FriendUserIds.Append(viewerUserId)
            .Except(access.BlockedUserIds)
            .Append(viewerUserId)
            .Distinct()
            .ToArray();
        var friendUserIds = access.FriendUserIds;
        var blockedUserIds = access.BlockedUserIds;
        var stories = await storiesRepository.LoadVisibleActiveStoriesAsync(now, authorIds, viewerUserId, blockedUserIds, friendUserIds, cancellationToken);

        var responses = await LoadResponsesAsync(stories, viewerUserId, cancellationToken);
        var groups = responses
            .GroupBy(story => story.Author.UserId)
            .Select(group => new StoryTrayAuthorResponse(
                group.First().Author,
                group.Any(story => !story.IsViewed && !story.CanManage),
                group.OrderBy(story => story.CreatedAtUtc).ThenBy(story => story.Id).ToArray()))
            .OrderByDescending(group => group.HasUnseenStories)
            .ThenByDescending(group => group.Author.UserId == viewerUserId)
            .ThenByDescending(group => group.Stories.Max(story => story.CreatedAtUtc))
            .ToArray();
        return new StoryTrayResponse(groups);
    }

    public async Task<StoryResponse> GetAsync(
        Guid viewerUserId,
        Guid storyId,
        CancellationToken cancellationToken = default)
    {
        var story = await storiesRepository.FindStoryAsync(storyId, cancellationToken);
        if (story is null || !await CanAccessAsync(story, viewerUserId, false, cancellationToken))
        {
            throw new BusinessException(ErrorCode.STORY_NOT_FOUND);
        }

        return (await LoadResponsesAsync([story], viewerUserId, cancellationToken))[0];
    }

    public async Task<MessageResponse> ReplyAsync(
        Guid actorUserId,
        Guid storyId,
        CreateStoryReplyRequest request,
        CancellationToken cancellationToken = default)
    {
        var content = request.Content;

        var story = await storiesRepository.FindStoryAsync(storyId, cancellationToken);
        if (story is null || !await CanAccessAsync(story, actorUserId, false, cancellationToken))
        {
            throw new BusinessException(ErrorCode.STORY_NOT_FOUND);
        }

        if (story.AuthorUserId == actorUserId)
        {
            throw new BusinessException(ErrorCode.CANNOT_REPLY_TO_OWN_STORY);
        }

        return await messagesService.SendStoryReplyAsync(
            actorUserId,
            story.AuthorUserId,
            story.Id,
            content,
            cancellationToken);
    }

    public async Task DeleteAsync(
        Guid actorUserId,
        Guid storyId,
        CancellationToken cancellationToken = default)
    {
        var story = await storiesRepository.FindStoryForUpdateAsync(storyId, cancellationToken);
        if (story is null || story.DeletedAtUtc is not null)
        {
            throw new BusinessException(ErrorCode.STORY_NOT_FOUND);
        }

        if (story.AuthorUserId != actorUserId)
        {
            throw new BusinessException(ErrorCode.STORY_DELETE_FORBIDDEN);
        }

        story.Delete(timeProvider.GetUtcNow());
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<StoryArchivePageResponse> GetArchiveAsync(
        Guid actorUserId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ValidateLimit(limit);

        if (!TryDecodeCursor(cursorValue, out ArchiveCursor? cursor))
        {
            throw new BusinessException(ErrorCode.INVALID_STORY_ARCHIVE_CURSOR);
        }

        var now = timeProvider.GetUtcNow();
        var query = storiesRepository.QueryArchivedStories(actorUserId, now);
        if (cursor is not null)
        {
            query = query.Where(story =>
                story.CreatedAtUtc < cursor.CreatedAtUtc ||
                (story.CreatedAtUtc == cursor.CreatedAtUtc && story.Id.CompareTo(cursor.Id) < 0));
        }

        var candidates = await query
            .OrderByDescending(story => story.CreatedAtUtc)
            .ThenByDescending(story => story.Id)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToArray();
        return new StoryArchivePageResponse(
            await LoadResponsesAsync(page, actorUserId, cancellationToken),
            candidates.Count > limit && page.Length > 0
                ? EncodeCursor(new ArchiveCursor(page[^1].CreatedAtUtc, page[^1].Id))
                : null);
    }

    public async Task<StoryMediaAccessResponse> GetMediaAccessAsync(
        Guid actorUserId,
        Guid storyId,
        bool poster,
        CancellationToken cancellationToken = default)
    {
        var story = await storiesRepository.FindStoryAsync(storyId, cancellationToken);
        if (story is null || !await CanAccessAsync(story, actorUserId, true, cancellationToken))
        {
            throw new BusinessException(ErrorCode.STORY_NOT_FOUND);
        }

        var access = poster
            ? await mediaReadService.FindPosterReadUrlAsync(story.MediaId, cancellationToken)
            : await mediaReadService.FindReadUrlAsync(story.MediaId, cancellationToken);
        if (access is null)
        {
            throw new BusinessException(ErrorCode.STORY_NOT_FOUND);
        }

        return StoriesMapper.ToMediaAccessResponse(access);
    }

    internal async Task<IReadOnlyList<StoryResponse>> LoadResponsesAsync(
        IReadOnlyCollection<Story> stories,
        Guid viewerUserId,
        CancellationToken cancellationToken)
    {
        if (stories.Count == 0)
        {
            return [];
        }

        var storyIds = stories.Select(story => story.Id).ToArray();
        var authorIds = stories.Select(story => story.AuthorUserId).Distinct().ToArray();
        var mediaIds = stories.Select(story => story.MediaId).Distinct().ToArray();
        var media = await storiesRepository.LoadMediaAsync(mediaIds, cancellationToken);
        var profiles = await LoadProfilesAsync(authorIds, cancellationToken);
        var viewedStoryIds = await storyViewsRepository.LoadViewedStoryIdsAsync(viewerUserId, storyIds, cancellationToken);
        var ownedStoryIds = stories
            .Where(story => story.AuthorUserId == viewerUserId)
            .Select(story => story.Id)
            .ToArray();
        var viewerCounts = ownedStoryIds.Length == 0
            ? new Dictionary<Guid, int>()
            : await storyViewsRepository.LoadViewerCountsAsync(ownedStoryIds, cancellationToken);
        var reactionCounts = await storyReactionsRepository.LoadReactionCountsAsync(storyIds, cancellationToken);
        var viewerReactions = await storyReactionsRepository.LoadViewerReactionsAsync(storyIds, viewerUserId, cancellationToken);

        var responses = new List<StoryResponse>(stories.Count);
        foreach (var story in stories)
        {
            if (!media.TryGetValue(story.MediaId, out var asset))
            {
                continue;
            }

            if (asset.MediaType == MediaType.VIDEO && string.IsNullOrWhiteSpace(asset.PosterUrl))
            {
                continue;
            }

            var profile = profiles.GetValueOrDefault(story.AuthorUserId) ??
                new ProfileRow(story.AuthorUserId, "Người dùng", null);
            var canManage = story.AuthorUserId == viewerUserId;
            responses.Add(StoriesMapper.ToStoryResponse(
                story,
                StoriesMapper.ToAuthorResponse(profile),
                StoriesMapper.ToMediaResponse(
                    asset,
                    asset.MediaType == MediaType.VIDEO ? "video/mp4" : asset.ContentType,
                    $"/api/stories/{story.Id}/media/access",
                    asset.MediaType == MediaType.VIDEO
                        ? $"/api/stories/{story.Id}/media/poster/access"
                        : null),
                !canManage && viewedStoryIds.Contains(story.Id),
                canManage,
                canManage ? viewerCounts.GetValueOrDefault(story.Id) : null,
                reactionCounts.GetValueOrDefault(story.Id),
                viewerReactions.GetValueOrDefault(story.Id)?.Type.ToString().ToLowerInvariant()));
        }

        return responses;
    }

    internal async Task<Dictionary<Guid, ProfileRow>> LoadProfilesAsync(
        IReadOnlyCollection<Guid> userIds,
        CancellationToken cancellationToken)
    {
        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync(userIds, cancellationToken);
        return profiles.Values
            .ToDictionary(profile => profile.UserId, profile => new ProfileRow(
                profile.UserId, profile.DisplayName, profile.AvatarUrl));
    }

    private async Task<StoryAccessContext> CreateAccessContextAsync(
        Guid viewerUserId,
        CancellationToken cancellationToken)
    {
        var snapshot = await userBlockService.GetAccessSnapshotAsync(viewerUserId, cancellationToken);
        return new StoryAccessContext(viewerUserId, snapshot.FriendUserIds, snapshot.BlockedUserIds);
    }

    internal async Task<bool> CanAccessAsync(
        Story story,
        Guid viewerUserId,
        bool allowExpiredForAuthor,
        CancellationToken cancellationToken)
    {
        if (story.DeletedAtUtc is not null)
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        if (story.AuthorUserId == viewerUserId)
        {
            return allowExpiredForAuthor || story.ExpiresAtUtc > now;
        }

        if (story.ExpiresAtUtc <= now)
        {
            return false;
        }

        var access = await CreateAccessContextAsync(viewerUserId, cancellationToken);
        if (access.BlockedUserIds.Contains(story.AuthorUserId))
        {
            return false;
        }

        return story.Privacy == PostPrivacy.PUBLIC ||
               (story.Privacy == PostPrivacy.FRIENDS &&
                access.FriendUserIds.Contains(story.AuthorUserId));
    }

    private static bool TryParsePrivacy(string? value, out PostPrivacy privacy)
    {
        privacy = value?.Trim().ToLowerInvariant() switch
        {
            "public" => PostPrivacy.PUBLIC,
            "friends" => PostPrivacy.FRIENDS,
            "onlyme" => PostPrivacy.ONLY_ME,
            _ => (PostPrivacy)(-1)
        };
        return Enum.IsDefined(privacy);
    }

    internal static void ValidateLimit(int limit)
    {
        if (limit is < 1 or > MaximumPageSize)
        {
            throw new BusinessException(ErrorCode.INVALID_PAGINATION with
            {
                Message = $"Số mục mỗi trang phải từ 1 đến {MaximumPageSize}."
            });
        }
    }

    internal static bool TryDecodeCursor<T>(string? value, out T? cursor)
    {
        cursor = default;
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        try
        {
            cursor = JsonSerializer.Deserialize<T>(Encoding.UTF8.GetString(WebEncoders.Base64UrlDecode(value)));
            return cursor is not null;
        }
        catch (ArgumentException) { return false; }
        catch (FormatException) { return false; }
        catch (JsonException) { return false; }
    }

    internal static string EncodeCursor<T>(T cursor) => WebEncoders.Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(cursor));

    private sealed record StoryAccessContext(
        Guid ViewerUserId,
        IReadOnlySet<Guid> FriendUserIds,
        IReadOnlySet<Guid> BlockedUserIds);

    internal sealed record ProfileRow(Guid UserId, string DisplayName, string? AvatarUrl);
    private sealed record ArchiveCursor(DateTimeOffset CreatedAtUtc, Guid Id);
}
