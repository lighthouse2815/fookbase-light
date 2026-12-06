using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Stories.DTOs.Requests;
using Fookbase.Api.Modules.Stories.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Stories.Controllers;

[ApiController]
[Authorize]
[Route("api/stories")]
public sealed class StoriesController(
    StoriesService storiesService,
    StoryReactionsService storyReactionsService,
    StoryViewsService storyViewsService) : ControllerBase
{
    [HttpGet]
    public async Task<IResult> GetTrayAsync(CancellationToken cancellationToken) =>
        Results.Ok(await storiesService.GetActiveTrayAsync(User.GetUserId(), cancellationToken));

    [HttpPost]
    public async Task<IResult> CreateAsync(
        CreateStoryRequest request,
        CancellationToken cancellationToken)
    {
        var story = await storiesService.CreateAsync(
            User.GetUserId(), request.MediaId, request.Caption, request.Privacy, cancellationToken);
        return Results.Created($"/api/stories/{story.Id}", story);
    }

    [HttpGet("archive")]
    public async Task<IResult> GetArchiveAsync(
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = StoriesService.DefaultPageSize) =>
        Results.Ok(await storiesService.GetArchiveAsync(User.GetUserId(), cursor, limit, cancellationToken));

    [HttpGet("{storyId:guid}")]
    public async Task<IResult> GetAsync(Guid storyId, CancellationToken cancellationToken) =>
        Results.Ok(await storiesService.GetAsync(User.GetUserId(), storyId, cancellationToken));

    [HttpDelete("{storyId:guid}")]
    public async Task<IResult> DeleteAsync(
        Guid storyId,
        CancellationToken cancellationToken)
    {
        await storiesService.DeleteAsync(User.GetUserId(), storyId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("{storyId:guid}/view")]
    public async Task<IResult> RecordViewAsync(
        Guid storyId,
        CancellationToken cancellationToken)
    {
        await storyViewsService.RecordViewAsync(User.GetUserId(), storyId, cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("{storyId:guid}/viewers")]
    public async Task<IResult> GetViewersAsync(
        Guid storyId,
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = StoriesService.DefaultPageSize) =>
        Results.Ok(await storyViewsService.GetViewersAsync(User.GetUserId(), storyId, cursor, limit, cancellationToken));

    [HttpPost("{storyId:guid}/reaction")]
    public async Task<IResult> SetReactionAsync(
        Guid storyId,
        SetStoryReactionRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await storyReactionsService.SetReactionAsync(User.GetUserId(), storyId, request.Type, cancellationToken));

    [HttpDelete("{storyId:guid}/reaction")]
    public async Task<IResult> RemoveReactionAsync(
        Guid storyId,
        CancellationToken cancellationToken)
    {
        await storyReactionsService.RemoveReactionAsync(User.GetUserId(), storyId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("{storyId:guid}/reply")]
    public async Task<IResult> ReplyAsync(
        Guid storyId,
        CreateStoryReplyRequest request,
        CancellationToken cancellationToken)
    {
        var message = await storiesService.ReplyAsync(User.GetUserId(), storyId, request.Content, cancellationToken);
        return Results.Created(
            $"/api/messages/conversations/{message.ConversationId}/messages/{message.Id}", message);
    }

    [HttpGet("{storyId:guid}/media/access")]
    public Task<IResult> GetVideoMediaAccessAsync(
        Guid storyId,
        CancellationToken cancellationToken) =>
        GetMediaAccessAsync(storyId, false, cancellationToken);

    [HttpGet("{storyId:guid}/media/poster/access")]
    public Task<IResult> GetPosterMediaAccessAsync(
        Guid storyId,
        CancellationToken cancellationToken) =>
        GetMediaAccessAsync(storyId, true, cancellationToken);

    private async Task<IResult> GetMediaAccessAsync(
        Guid storyId,
        bool poster,
        CancellationToken cancellationToken) =>
        Results.Ok(await storiesService.GetMediaAccessAsync(User.GetUserId(), storyId, poster, cancellationToken));
}
