using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Posts.Controllers;

[ApiController]
[Authorize]
[Route("api/posts")]
public sealed class PostSharesController(PostSharesService postSharesService) : ControllerBase
{
    [HttpPost("{postId:guid}/shares")]
    public async Task<IResult> SharePostAsync(
        Guid postId,
        CreatePostShareRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        var result = await postSharesService.SharePostAsync(
            actorUserId,
            postId,
            request.DestinationType,
            request.DestinationId,
            request.Caption,
            cancellationToken);
        return Results.Created($"/api/posts/{postId}/shares/{result.Id}", result);
    }
}
