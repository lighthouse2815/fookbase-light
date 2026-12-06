using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Photos.DTOs.Requests;
using Fookbase.Api.Modules.Photos.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Photos.Controllers;

[ApiController]
[Route("api/albums")]
public sealed class PhotoAlbumsController(PhotoAlbumService photoAlbumService, AlbumMediaService albumMediaService) : ControllerBase
{
    [HttpPost]
    [Authorize]
    public async Task<IResult> CreateAsync(
        CreatePhotoAlbumRequest request,
        CancellationToken cancellationToken)
    {
        var photoAlbum = await photoAlbumService.CreateAsync(User.GetUserId(), request, cancellationToken);
        return Results.Created($"/api/albums/{photoAlbum.Id}", photoAlbum);
    }

    [HttpGet("{albumId:guid}")]
    [AllowAnonymous]
    public async Task<IResult> GetAsync(Guid albumId, CancellationToken cancellationToken)
    {
        var photoAlbum = await photoAlbumService.GetAsync(albumId, User.GetUserIdOrNull(), cancellationToken);
        return Results.Ok(photoAlbum);
    }

    [HttpPatch("{albumId:guid}")]
    [Authorize]
    public async Task<IResult> UpdateAsync(
        Guid albumId,
        UpdatePhotoAlbumRequest request,
        CancellationToken cancellationToken)
    {
        var photoAlbum = await photoAlbumService.UpdateAsync(User.GetUserId(), albumId, request, cancellationToken);
        return Results.Ok(photoAlbum);
    }

    [HttpDelete("{albumId:guid}")]
    [Authorize]
    public async Task<IResult> DeleteAsync(Guid albumId, CancellationToken cancellationToken)
    {
        await photoAlbumService.DeleteAsync(User.GetUserId(), albumId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("{albumId:guid}/media")]
    [Authorize]
    public async Task<IResult> AddMediaAsync(
        Guid albumId,
        AddAlbumMediaRequest request,
        CancellationToken cancellationToken)
    {
        var albumMedia = await albumMediaService.AddMediaAsync(User.GetUserId(), albumId, request.MediaId, cancellationToken);
        return Results.Created($"/api/albums/{albumId}/media/{request.MediaId}", albumMedia);
    }

    [HttpGet("{albumId:guid}/media")]
    [AllowAnonymous]
    public async Task<IResult> GetMediaAsync(
        Guid albumId,
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = 20)
    {
        var albumMediaPage = await albumMediaService.GetMediaAsync(albumId, User.GetUserIdOrNull(), cursor, limit, cancellationToken);
        return Results.Ok(albumMediaPage);
    }

    [HttpGet("{albumId:guid}/media/{mediaId:guid}")]
    [AllowAnonymous]
    public async Task<IResult> GetPhotoAsync(
        Guid albumId,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        var photoDetail = await albumMediaService.GetPhotoAsync(albumId, mediaId, User.GetUserIdOrNull(), cancellationToken);
        return Results.Ok(photoDetail);
    }

    [HttpGet("{albumId:guid}/media/{mediaId:guid}/access")]
    [AllowAnonymous]
    public async Task<IResult> GetPhotoAccessAsync(
        Guid albumId,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        var photoDetail = await albumMediaService.GetPhotoAsync(albumId, mediaId, User.GetUserIdOrNull(), cancellationToken);
        return Results.Redirect(photoDetail.Url);
    }

    [HttpPatch("{albumId:guid}/media/{mediaId:guid}")]
    [Authorize]
    public async Task<IResult> UpdateCaptionAsync(
        Guid albumId,
        Guid mediaId,
        UpdateAlbumMediaRequest request,
        CancellationToken cancellationToken)
    {
        var albumMedia = await albumMediaService.UpdateCaptionAsync(
            User.GetUserId(), albumId, mediaId, request, cancellationToken);
        return Results.Ok(albumMedia);
    }

    [HttpDelete("{albumId:guid}/media/{mediaId:guid}")]
    [Authorize]
    public async Task<IResult> RemoveMediaAsync(
        Guid albumId,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        await albumMediaService.RemoveMediaAsync(User.GetUserId(), albumId, mediaId, cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("/api/users/{userId:guid}/albums")]
    [AllowAnonymous]
    public async Task<IResult> GetUserAlbumsAsync(
        Guid userId,
        CancellationToken cancellationToken,
        string? cursor = null,
        int limit = 20)
    {
        var photoAlbumsPage = await photoAlbumService.GetUserAlbumsAsync(
            userId, User.GetUserIdOrNull(), cursor, limit, cancellationToken);
        return Results.Ok(photoAlbumsPage);
    }
}
