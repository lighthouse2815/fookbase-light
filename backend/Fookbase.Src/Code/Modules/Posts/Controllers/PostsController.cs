using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Posts.Controllers;

[ApiController]
[Route("api/posts")]
public sealed class PostsController(PostsUseCase useCase) : ControllerBase
{
    [HttpPost]
    [Authorize]
    public async Task<IResult> CreatePostAsync(
        CreatePostRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.CreatePostAsync(
            actorUserId, request.Content, request.Privacy, request.MediaIds ?? [], request.TextBackground, cancellationToken);
        return Results.Created($"/api/posts/{result.Id}", result);
    }

    [HttpPut("{postId:guid}")]
    [Authorize]
    public async Task<IResult> UpdatePostAsync(
        Guid postId,
        UpdatePostRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.UpdatePostAsync(
            actorUserId, postId, request.Content, request.Privacy, request.MediaIds ?? [], cancellationToken);
        return Results.Ok(result);
    }

    [HttpDelete("{postId:guid}")]
    [Authorize]
    public async Task<IResult> DeletePostAsync(
        Guid postId,
        CancellationToken cancellationToken)
    {
        await useCase.DeletePostAsync(User.GetUserId(), postId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPut("{postId:guid}/pin")]
    [Authorize]
    public async Task<IResult> PinPostAsync(
        Guid postId,
        CancellationToken cancellationToken)
    {
        var result = await useCase.SetPostPinnedAsync(User.GetUserId(), postId, true, cancellationToken);
        return Results.Ok(result);
    }

    [HttpDelete("{postId:guid}/pin")]
    [Authorize]
    public async Task<IResult> UnpinPostAsync(
        Guid postId,
        CancellationToken cancellationToken)
    {
        var result = await useCase.SetPostPinnedAsync(User.GetUserId(), postId, false, cancellationToken);
        return Results.Ok(result);
    }

    [HttpGet("{postId:guid}")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicPosts)]
    [AllowAnonymous]
    public async Task<IResult> GetPostAsync(
        Guid postId,
        CancellationToken cancellationToken)
    {
        var viewerUserId = User.Identity?.IsAuthenticated == true ? User.GetUserId() : (Guid?)null;

        var result = await useCase.GetPostAsync(viewerUserId, postId, cancellationToken);
        return Results.Ok(result);
    }

    [HttpGet("feed")]
    [Authorize]
    public async Task<IResult> GetFeedAsync(
        CancellationToken cancellationToken,
        int offset = 0,
        int limit = 20)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.GetFeedAsync(actorUserId, offset, limit, cancellationToken);
        return Results.Ok(result);
    }

    [HttpGet("search")]
    [Authorize]
    public async Task<IResult> SearchPostsAsync(
        CancellationToken cancellationToken,
        string? query = null,
        int offset = 0,
        int limit = 20)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.SearchPostsAsync(actorUserId, query, offset, limit, cancellationToken);
        return Results.Ok(result);
    }

    [HttpGet("users/{authorUserId:guid}")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicPosts)]
    [AllowAnonymous]
    public async Task<IResult> GetUserPostsAsync(
        Guid authorUserId,
        CancellationToken cancellationToken,
        int offset = 0,
        int limit = 20)
    {
        var viewerUserId = User.Identity?.IsAuthenticated == true ? User.GetUserId() : (Guid?)null;

        var result = await useCase.GetUserPostsAsync(
            viewerUserId, authorUserId, offset, limit, cancellationToken);
        return Results.Ok(result);
    }

    [HttpGet("{postId:guid}/media/{mediaId:guid}/access")]
    [Authorize]
    public async Task<IResult> GetMediaAccessAsync(
        Guid postId,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();
        var result = await useCase.GetMediaAccessAsync(actorUserId, postId, mediaId, cancellationToken);
        return Results.Ok(result);
    }
}
