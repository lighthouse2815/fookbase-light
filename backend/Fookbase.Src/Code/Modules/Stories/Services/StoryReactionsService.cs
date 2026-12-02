using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Stories.Domain.Enums;
using Fookbase.Api.Modules.Stories.DTOs.Responses;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Stories.Repositories;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.Stories.Services;

public sealed class StoryReactionsService(
    StoryReactionsRepository repository,
    StoriesRepository storiesRepository,
    StoriesService storiesService,
    FookbaseUnitOfWork unitOfWork,
    NotificationService notificationService,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<StoryResponse>> SetReactionAsync(
        Guid actorUserId,
        Guid storyId,
        string? reactionType,
        CancellationToken cancellationToken = default)
    {
        if (!TryParseReaction(reactionType, out var parsedReaction))
        {
            return ApplicationResult<StoryResponse>.Failure(new ApplicationError(
                "invalid_story_reaction",
                "Story reaction must be one of: like, love, haha, wow, sad, angry.",
                ApplicationErrorType.VALIDATION));
        }

        var story = await storiesRepository.FindStoryForUpdateAsync(storyId, cancellationToken);
        if (story is null || !await storiesService.CanAccessAsync(story, actorUserId, false, cancellationToken))
        {
            return StoriesService.NotFound<StoryResponse>();
        }

        if (story.AuthorUserId == actorUserId)
        {
            return ApplicationResult<StoryResponse>.Failure(new ApplicationError(
                "cannot_react_to_own_story",
                "You cannot react to your own story.",
                ApplicationErrorType.FORBIDDEN));
        }

        var now = timeProvider.GetUtcNow();
        var reaction = await repository.FindForUpdateAsync(storyId, actorUserId, cancellationToken);
        if (reaction is null)
        {
            await repository.InsertAsync(
                new StoryReaction(storyId, actorUserId, parsedReaction, now), cancellationToken: cancellationToken);
        }
        else
        {
            reaction.Change(parsedReaction, now);
        }

        var notification = await notificationService.QueueAsync(
            story.AuthorUserId,
            actorUserId,
            NotificationType.STORY_REACTION,
            NotificationEntityType.STORY,
            story.Id,
            cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        return ApplicationResult<StoryResponse>.Success(
            (await storiesService.LoadResponsesAsync([story], actorUserId, cancellationToken))[0]);
    }

    public async Task<ApplicationResult> RemoveReactionAsync(
        Guid actorUserId,
        Guid storyId,
        CancellationToken cancellationToken = default)
    {
        var story = await storiesRepository.FindStoryAsync(storyId, cancellationToken);
        if (story is null || !await storiesService.CanAccessAsync(story, actorUserId, false, cancellationToken))
        {
            return StoriesService.NotFound();
        }

        var reaction = await repository.FindForUpdateAsync(storyId, actorUserId, cancellationToken);
        if (reaction is not null)
        {
            await repository.DeleteAsync(reaction, cancellationToken: cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        return ApplicationResult.Success();
    }

    private static bool TryParseReaction(string? value, out StoryReactionType reaction)
    {
        reaction = value?.Trim().ToLowerInvariant() switch
        {
            "like" => StoryReactionType.LIKE,
            "love" => StoryReactionType.LOVE,
            "haha" => StoryReactionType.HAHA,
            "wow" => StoryReactionType.WOW,
            "sad" => StoryReactionType.SAD,
            "angry" => StoryReactionType.ANGRY,
            _ => (StoryReactionType)(-1)
        };
        return Enum.IsDefined(reaction);
    }
}
