using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Reels.DTOs.Requests;
using Fookbase.Api.Modules.Reels.Services;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Reels.Controllers;

[ApiController]
[Authorize]
[Route("api/reels")]
public sealed class ReelsController(ReelsService reelsService) : ControllerBase
{
    [HttpPost]
    public async Task<IResult> CreateAsync(
        CreateReelRequest request,
        CancellationToken cancellationToken)
    {
        var reel = await reelsService.CreateAsync(User.GetUserId(), request.Caption, request.Privacy,
            request.VideoMediaId, cancellationToken);
        return Results.Created($"/api/reels/{reel.Id}", reel);
    }

    [HttpGet]
    public async Task<IResult> GetFeedAsync(
        [FromQuery] ReelFeedRequest request,
        CancellationToken cancellationToken)
    {
        var feed = await reelsService.GetFeedAsync(User.GetUserId(), request.Mode, request.Cursor, request.Limit, cancellationToken);
        return Results.Ok(feed);
    }

    [HttpGet("{reelId:guid}")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicPosts)]
    [AllowAnonymous]
    public async Task<IResult> GetAsync(
        Guid reelId,
        CancellationToken cancellationToken)
    {
        var viewerUserId = User.Identity?.IsAuthenticated == true ? User.GetUserId() : (Guid?)null;
        var reel = await reelsService.GetAsync(viewerUserId, reelId, cancellationToken);
        return Results.Ok(reel);
    }

    [HttpGet("{reelId:guid}/video/access")]
    public Task<IResult> GetVideoAccessAsync(
        Guid reelId,
        CancellationToken cancellationToken) =>
        GetMediaAccessAsync(reelId, false, cancellationToken);

    [HttpGet("{reelId:guid}/poster/access")]
    public Task<IResult> GetPosterAccessAsync(
        Guid reelId,
        CancellationToken cancellationToken) =>
        GetMediaAccessAsync(reelId, true, cancellationToken);

    [HttpPost("{reelId:guid}/views")]
    public async Task<IResult> RecordViewAsync(
        Guid reelId,
        CreateReelViewRequest request,
        CancellationToken cancellationToken)
    {
        await reelsService.RecordViewAsync(User.GetUserId(), reelId, request.WatchDurationMs,
            request.Completed, request.Replayed, cancellationToken);
        return Results.NoContent();
    }

    private async Task<IResult> GetMediaAccessAsync(Guid reelId, bool poster, CancellationToken cancellationToken)
    {
        var mediaAccess = await reelsService.GetMediaAccessAsync(User.GetUserId(), reelId, poster, cancellationToken);
        return Results.Ok(mediaAccess);
    }
}
