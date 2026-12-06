using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Posts.Controllers;

[ApiController]
[Authorize]
[Route("api/posts")]
public sealed class SavedPostsController(SavedPostsService savedPostsService) : ControllerBase
{
    [HttpGet("saved")]
    public async Task<IResult> GetSavedPostsAsync(
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = SavedPostsService.DefaultPageSize)
    {
        var actorUserId = User.GetUserId();

        var result = await savedPostsService.GetSavedPostsAsync(actorUserId, cursor, limit, cancellationToken);
        return Results.Ok(result);
    }

    [HttpPost("{postId:guid}/save")]
    public async Task<IResult> SavePostAsync(
        Guid postId,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        await savedPostsService.SavePostAsync(actorUserId, postId, cancellationToken);
        return Results.NoContent();
    }

    [HttpDelete("{postId:guid}/save")]
    public async Task<IResult> RemoveSavedPostAsync(
        Guid postId,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        await savedPostsService.RemoveSavedPostAsync(actorUserId, postId, cancellationToken);
        return Results.NoContent();
    }
}
