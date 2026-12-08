using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Stories.Domain.Enums;
using Fookbase.Api.Modules.Stories.DTOs.Requests;
using Fookbase.Api.Modules.Stories.DTOs.Responses;
using Fookbase.Api.Modules.Stories.Entities;
using Fookbase.Api.Modules.Stories.Repositories;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Stories.Services;

public sealed class StoryReactionsService(
    StoryReactionsRepository storyReactionsRepository,
    StoriesRepository storiesRepository,
    StoriesService storiesService,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    NotificationService notificationService,
    TimeProvider timeProvider)
{
    public async Task<StoryResponse> SetReactionAsync(
        Guid actorUserId,
        Guid storyId,
        SetStoryReactionRequest request,
        CancellationToken cancellationToken = default)
    {
        var reactionType = request.Type;

        if (!TryParseReaction(reactionType, out var parsedReaction))
        {
            throw new BusinessException(ErrorCode.INVALID_STORY_REACTION);
        }

        var story = await storiesRepository.FindStoryForUpdateAsync(storyId, cancellationToken);
        if (story is null || !await storiesService.CanAccessAsync(story, actorUserId, false, cancellationToken))
        {
            throw new BusinessException(ErrorCode.STORY_NOT_FOUND);
        }

        if (story.AuthorUserId == actorUserId)
        {
            throw new BusinessException(ErrorCode.CANNOT_REACT_TO_OWN_STORY);
        }

        var now = timeProvider.GetUtcNow();
        var reaction = await storyReactionsRepository.FindForUpdateAsync(storyId, actorUserId, cancellationToken);
        if (reaction is null)
        {
            await storyReactionsRepository.InsertAsync(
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
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null)
        {
            await notificationService.PublishAsync(notification, cancellationToken);
        }

        return (await storiesService.LoadResponsesAsync([story], actorUserId, cancellationToken))[0];
    }

    public async Task RemoveReactionAsync(
        Guid actorUserId,
        Guid storyId,
        CancellationToken cancellationToken = default)
    {
        var story = await storiesRepository.FindStoryAsync(storyId, cancellationToken);
        if (story is null || !await storiesService.CanAccessAsync(story, actorUserId, false, cancellationToken))
        {
            throw new BusinessException(ErrorCode.STORY_NOT_FOUND);
        }

        var reaction = await storyReactionsRepository.FindForUpdateAsync(storyId, actorUserId, cancellationToken);
        if (reaction is not null)
        {
            await storyReactionsRepository.DeleteAsync(reaction, cancellationToken: cancellationToken);
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        }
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
