using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Posts.Controllers;

[ApiController]
[Authorize]
[Route("api/posts")]
public sealed class PostReactionsController(PostsUseCase useCase) : ControllerBase
{
    [HttpGet("{postId:guid}/reactions")]
    public async Task<IResult> GetReactionsAsync(
        Guid postId,
        CancellationToken cancellationToken,
        string? type = null,
        int offset = 0,
        int limit = 100)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.GetReactionsAsync(
            actorUserId, postId, type, offset, limit, cancellationToken);
        return Results.Ok(result);
    }

    [HttpPut("{postId:guid}/reaction")]
    public async Task<IResult> SetReactionAsync(
        Guid postId,
        SetReactionRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.SetReactionAsync(
            actorUserId, postId, request.Type, cancellationToken);
        return Results.Ok(result);
    }

    [HttpDelete("{postId:guid}/reaction")]
    public async Task<IResult> RemoveReactionAsync(
        Guid postId,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.RemoveReactionAsync(actorUserId, postId, cancellationToken);
        return Results.Ok(result);
    }
}
