using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Media.DTOs.Requests;
using Fookbase.Api.Modules.Media.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Media.Controllers;

[ApiController]
[Authorize]
[Route("api/media")]
public sealed class MediaController(MediaService mediaService, MediaReadService mediaReadService) : ControllerBase
{
    [HttpPost("uploads")]
    public async Task<IResult> CreateUploadAsync(
        CreateUploadRequest request,
        CancellationToken cancellationToken)
    {
        var response = await mediaService.CreateUploadAsync(User.GetUserId(), request, cancellationToken);
        return Results.Created($"/api/media/{response.MediaId}", response);
    }

    [HttpPost("{mediaId:guid}/complete")]
    public async Task<IResult> CompleteAsync(
        Guid mediaId,
        [FromHeader(Name = "X-Media-Upload-Token")] string? completionToken,
        CancellationToken cancellationToken)
    {
        var response = await mediaService.CompleteAsync(User.GetUserId(), mediaId, completionToken, cancellationToken);
        return Results.Ok(response);
    }

    [HttpGet("{mediaId:guid}")]
    public async Task<IResult> GetMetadataAsync(
        Guid mediaId, CancellationToken cancellationToken)
    {
        var response = await mediaService.GetMetadataAsync(User.GetUserId(), mediaId, cancellationToken);
        return Results.Ok(response);
    }

    [HttpDelete("{mediaId:guid}")]
    public async Task<IResult> DeleteAsync(
        Guid mediaId, CancellationToken cancellationToken)
    {
        await mediaService.DeleteAsync(User.GetUserId(), mediaId, cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("{mediaId:guid}/access")]
    public async Task<IResult> GetOwnerReadUrlAsync(
        Guid mediaId, CancellationToken cancellationToken)
    {
        var response = await mediaReadService.CreateOwnerReadUrlAsync(User.GetUserId(), mediaId, false, cancellationToken);
        return Results.Ok(response);
    }

    [HttpGet("{mediaId:guid}/poster/access")]
    public async Task<IResult> GetOwnerPosterReadUrlAsync(
        Guid mediaId, CancellationToken cancellationToken)
    {
        var response = await mediaReadService.CreateOwnerReadUrlAsync(User.GetUserId(), mediaId, true, cancellationToken);
        return Results.Ok(response);
    }
}
