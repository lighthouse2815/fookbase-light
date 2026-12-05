using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Events.DTOs.Requests;
using Fookbase.Api.Modules.Events.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Events.Controllers;

[ApiController]
[Authorize]
[Route("api/events")]
public sealed class EventPostsController(EventPostsService eventPostsService) : ControllerBase
{
    [HttpPost("{eventId:guid}/posts")]
    public async Task<IResult> CreatePostAsync(
        Guid eventId,
        CreateEventPostRequest createEventPostRequest,
        CancellationToken cancellationToken)
    {
        var postResponse = await eventPostsService.CreatePostAsync(
            User.GetUserId(),
            eventId,
            createEventPostRequest,
            cancellationToken);

        return Results.Created(
            $"/api/posts/{postResponse.Id}",
            postResponse);
    }

    [HttpGet("{eventId:guid}/posts")]
    public async Task<IResult> GetPostsAsync(
        Guid eventId,
        CancellationToken cancellationToken,
        [Range(0, 10_000, ErrorMessage = "Vị trí bắt đầu phải từ {1} đến {2}.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        var eventPostsResponse = await eventPostsService.PostsAsync(
            User.GetUserId(),
            eventId,
            offset,
            limit,
            cancellationToken);

        return Results.Ok(eventPostsResponse);
    }
}
