using Fookbase.Api.Modules.Stories.Mappers;
using Fookbase.Api.Modules.Stories.DTOs.Responses;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Stories.Repositories;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Stories.Services;

public sealed class StoryViewsService(
    StoryViewsRepository repository,
    StoriesRepository storiesRepository,
    StoryReactionsRepository reactionsRepository,
    StoriesService storiesService,
    FookbaseUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult> RecordViewAsync(
        Guid viewerUserId,
        Guid storyId,
        CancellationToken cancellationToken = default)
    {
        var story = await storiesRepository.FindStoryForUpdateAsync(storyId, cancellationToken);
        if (story is null || !await storiesService.CanAccessAsync(story, viewerUserId, false, cancellationToken))
        {
            return StoriesService.NotFound();
        }

        if (story.AuthorUserId == viewerUserId)
        {
            return ApplicationResult.Success();
        }

        var now = timeProvider.GetUtcNow();
        var view = await repository.FindForUpdateAsync(storyId, viewerUserId, cancellationToken);
        if (view is null)
        {
            await repository.InsertAsync(
                new StoryView(storyId, viewerUserId, now), cancellationToken: cancellationToken);
        }
        else
        {
            view.Refresh(now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult<StoryViewersPageResponse>> GetViewersAsync(
        Guid actorUserId,
        Guid storyId,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (!StoriesService.TryValidateLimit(limit, out var error))
        {
            return ApplicationResult<StoryViewersPageResponse>.Failure(error!);
        }

        if (!StoriesService.TryDecodeCursor(cursorValue, out ViewerCursor? cursor))
        {
            return ApplicationResult<StoryViewersPageResponse>.Failure(new ApplicationError(
                "invalid_story_viewer_cursor",
                "The story viewer cursor is invalid.",
                ApplicationErrorType.VALIDATION));
        }

        var story = await storiesRepository.FindActiveStoryAsync(storyId, cancellationToken);
        if (story is null)
        {
            return StoriesService.NotFound<StoryViewersPageResponse>();
        }

        if (story.AuthorUserId != actorUserId)
        {
            return ApplicationResult<StoryViewersPageResponse>.Failure(new ApplicationError(
                "story_viewers_forbidden",
                "Only the story author can see its viewers.",
                ApplicationErrorType.FORBIDDEN));
        }

        var query = await repository.QueryStoryViewsAsync(storyId);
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
            : await reactionsRepository.LoadReactionsAsync(storyId, viewerIds, cancellationToken);
        var items = page.Select(view =>
        {
            var profile = profiles.GetValueOrDefault(view.ViewerUserId) ??
                new StoriesService.ProfileRow(view.ViewerUserId, "unknown", "Unknown", null);
            return StoriesMapper.ToViewerResponse(
                profile,
                view.ViewedAtUtc,
                reactions.GetValueOrDefault(view.ViewerUserId)?.Type.ToString().ToLowerInvariant());
        }).ToArray();
        return ApplicationResult<StoryViewersPageResponse>.Success(new StoryViewersPageResponse(
            items,
            candidates.Count > limit && page.Length > 0
                ? StoriesService.EncodeCursor(new ViewerCursor(page[^1].ViewedAtUtc, page[^1].ViewerUserId))
                : null));
    }

    private sealed record ViewerCursor(DateTimeOffset ViewedAtUtc, Guid ViewerUserId);
}
