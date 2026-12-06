using Fookbase.Api.Modules.Stories.DTOs.Responses;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Stories.Mappers;
using Fookbase.Api.Modules.Stories.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Stories.Services;

public sealed class StoryViewsService(
    StoryViewsRepository storyViewsRepository,
    StoriesRepository storiesRepository,
    StoryReactionsRepository storyReactionsRepository,
    StoriesService storiesService,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    TimeProvider timeProvider)
{
    public async Task RecordViewAsync(
        Guid viewerUserId,
        Guid storyId,
        CancellationToken cancellationToken = default)
    {
        var story = await storiesRepository.FindStoryForUpdateAsync(storyId, cancellationToken);
        if (story is null || !await storiesService.CanAccessAsync(story, viewerUserId, false, cancellationToken))
        {
            throw new BusinessException(ErrorCode.STORY_NOT_FOUND);
        }

        if (story.AuthorUserId == viewerUserId)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var view = await storyViewsRepository.FindForUpdateAsync(storyId, viewerUserId, cancellationToken);
        if (view is null)
        {
            await storyViewsRepository.InsertAsync(
                new StoryView(storyId, viewerUserId, now), cancellationToken: cancellationToken);
        }
        else
        {
            view.Refresh(now);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<StoryViewersPageResponse> GetViewersAsync(
        Guid actorUserId,
        Guid storyId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        StoriesService.ValidateLimit(limit);

        if (!StoriesService.TryDecodeCursor(cursorValue, out ViewerCursor? cursor))
        {
            throw new BusinessException(ErrorCode.INVALID_STORY_VIEWER_CURSOR);
        }

        var story = await storiesRepository.FindActiveStoryAsync(storyId, cancellationToken);
        if (story is null)
        {
            throw new BusinessException(ErrorCode.STORY_NOT_FOUND);
        }

        if (story.AuthorUserId != actorUserId)
        {
            throw new BusinessException(ErrorCode.STORY_VIEWERS_FORBIDDEN);
        }

        var query = storyViewsRepository.QueryStoryViews(storyId);
        if (cursor is not null)
        {
            query = query.Where(view =>
                view.ViewedAtUtc < cursor.ViewedAtUtc ||
                (view.ViewedAtUtc == cursor.ViewedAtUtc &&
                 view.ViewerUserId.CompareTo(cursor.ViewerUserId) < 0));
        }

        var candidates = await query
            .OrderByDescending(view => view.ViewedAtUtc)
            .ThenByDescending(view => view.ViewerUserId)
            .Take(limit + 1)
            .ToListAsync(cancellationToken);
        var page = candidates.Take(limit).ToArray();
        var viewerIds = page.Select(view => view.ViewerUserId).ToArray();
        var profiles = await storiesService.LoadProfilesAsync(viewerIds, cancellationToken);
        var reactions = viewerIds.Length == 0
            ? new Dictionary<Guid, StoryReaction>()
            : await storyReactionsRepository.LoadReactionsAsync(storyId, viewerIds, cancellationToken);
        var items = page.Select(view =>
        {
            var profile = profiles.GetValueOrDefault(view.ViewerUserId) ??
                new StoriesService.ProfileRow(view.ViewerUserId, "Người dùng", null);
            return StoriesMapper.ToViewerResponse(
                profile,
                view.ViewedAtUtc,
                reactions.GetValueOrDefault(view.ViewerUserId)?.Type.ToString().ToLowerInvariant());
        }).ToArray();
        return new StoryViewersPageResponse(
            items,
            candidates.Count > limit && page.Length > 0
                ? StoriesService.EncodeCursor(new ViewerCursor(page[^1].ViewedAtUtc, page[^1].ViewerUserId))
                : null);
    }

    private sealed record ViewerCursor(DateTimeOffset ViewedAtUtc, Guid ViewerUserId);
}
