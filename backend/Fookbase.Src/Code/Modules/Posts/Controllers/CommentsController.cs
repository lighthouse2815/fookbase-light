using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Posts.DTOs.Requests;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Posts.Controllers;

[ApiController]
[Route("api/posts")]
public sealed class CommentsController(PostsUseCase useCase) : ControllerBase
{
    [HttpPost("{postId:guid}/comments")]
    [Authorize]
    public async Task<IResult> CreateCommentAsync(
        Guid postId,
        CreateCommentRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.CreateCommentAsync(
            actorUserId, postId, request.ParentCommentId, request.Content, cancellationToken);
        return Results.Created($"/api/posts/comments/{result.Id}", result);
    }

    [HttpPut("comments/{commentId:guid}")]
    [Authorize]
    public async Task<IResult> UpdateCommentAsync(
        Guid commentId,
        UpdateCommentRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.UpdateCommentAsync(
            actorUserId, commentId, request.Content, cancellationToken);
        return Results.Ok(result);
    }

    [HttpDelete("comments/{commentId:guid}")]
    [Authorize]
    public async Task<IResult> DeleteCommentAsync(
        Guid commentId,
        CancellationToken cancellationToken)
    {
        await useCase.DeleteCommentAsync(User.GetUserId(), commentId, cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("{postId:guid}/comments")]
    [AllowAnonymous]
    public async Task<IResult> GetCommentsAsync(
        Guid postId,
        CancellationToken cancellationToken,
        int offset = 0,
        int limit = 20)
    {
        var viewerUserId = User.Identity?.IsAuthenticated == true ? User.GetUserId() : (Guid?)null;

        var result = await useCase.GetCommentsAsync(
            viewerUserId, postId, offset, limit, cancellationToken);
        return Results.Ok(result);
    }

    [HttpPut("comments/{commentId:guid}/reaction")]
    [Authorize]
    public async Task<IResult> SetCommentReactionAsync(
        Guid commentId,
        SetReactionRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.SetCommentReactionAsync(
            actorUserId, commentId, request.Type, cancellationToken);
        return Results.Ok(result);
    }

    [HttpDelete("comments/{commentId:guid}/reaction")]
    [Authorize]
    public async Task<IResult> RemoveCommentReactionAsync(
        Guid commentId,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();

        var result = await useCase.RemoveCommentReactionAsync(actorUserId, commentId, cancellationToken);
        return Results.Ok(result);
    }
}
