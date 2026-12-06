using Fookbase.Api.Modules.Events.DTOs.Requests;
using Fookbase.Api.Modules.Events.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Events.Controllers;

[ApiController]
[Authorize]
[Route("api/events")]
public sealed class EventsController(EventsService eventsService) : ControllerBase
{
    [HttpPost]
    public async Task<IResult> CreateAsync(
        CreateEventRequest createEventRequest,
        CancellationToken cancellationToken)
    {
        var eventResponse = await eventsService.CreateAsync(
            User.GetUserId(),
            createEventRequest,
            cancellationToken);

        return Results.Created(
            $"/api/events/{eventResponse.Id}",
            eventResponse);
    }

    [HttpGet("{eventId:guid}")]
    public async Task<IResult> GetAsync(
        Guid eventId,
        CancellationToken cancellationToken)
    {
        var eventResponse = await eventsService.GetAsync(
            eventId,
            User.GetUserIdOrNull(),
            cancellationToken);

        return Results.Ok(eventResponse);
    }

    [HttpPatch("{eventId:guid}")]
    public async Task<IResult> UpdateAsync(
        Guid eventId,
        UpdateEventRequest updateEventRequest,
        CancellationToken cancellationToken)
    {
        var eventResponse = await eventsService.UpdateAsync(
            User.GetUserId(),
            eventId,
            updateEventRequest,
            cancellationToken);

        return Results.Ok(eventResponse);
    }

    [HttpDelete("{eventId:guid}")]
    public async Task<IResult> DeleteAsync(
        Guid eventId,
        CancellationToken cancellationToken)
    {
        await eventsService.DeleteAsync(
            User.GetUserId(),
            eventId,
            cancellationToken);

        return Results.NoContent();
    }

    [HttpPost("{eventId:guid}/publish")]
    public async Task<IResult> PublishAsync(
        Guid eventId,
        CancellationToken cancellationToken)
    {
        var eventResponse = await eventsService.PublishAsync(
            User.GetUserId(),
            eventId,
            cancellationToken);

        return Results.Ok(eventResponse);
    }

    [HttpPost("{eventId:guid}/cancel")]
    public async Task<IResult> CancelAsync(
        Guid eventId,
        CancellationToken cancellationToken)
    {
        var eventResponse = await eventsService.CancelAsync(
            User.GetUserId(),
            eventId,
            cancellationToken);

        return Results.Ok(eventResponse);
    }

    [HttpGet("mine")]
    public async Task<IResult> GetMineAsync(
        [FromQuery] EventListRequest request,
        CancellationToken cancellationToken)
    {
        var eventsResponse = await eventsService.GetMineAsync(
            User.GetUserId(),
            request,
            cancellationToken);

        return Results.Ok(eventsResponse);
    }

    [HttpGet("upcoming")]
    public async Task<IResult> GetUpcomingAsync(
        [FromQuery] EventListRequest request,
        CancellationToken cancellationToken)
    {
        var eventsResponse = await eventsService.UpcomingAsync(
            User.GetUserId(),
            request,
            cancellationToken);

        return Results.Ok(eventsResponse);
    }

    [HttpGet("friends-and-following")]
    public async Task<IResult> GetFriendsAndFollowingAsync(
        [FromQuery] EventListRequest request,
        CancellationToken cancellationToken)
    {
        var eventsResponse = await eventsService.GetFriendsAndFollowingAsync(
            User.GetUserId(),
            request,
            cancellationToken);

        return Results.Ok(eventsResponse);
    }

    [HttpGet("history")]
    public async Task<IResult> GetHistoryAsync(
        [FromQuery] EventListRequest request,
        CancellationToken cancellationToken)
    {
        var eventsResponse = await eventsService.GetHistoryAsync(
            User.GetUserId(),
            request,
            cancellationToken);

        return Results.Ok(eventsResponse);
    }

    [HttpGet("discover")]
    public async Task<IResult> DiscoverAsync(
        [FromQuery] EventListRequest request,
        CancellationToken cancellationToken,
        string? query = null)
    {
        var eventsResponse = await eventsService.DiscoverAsync(
            User.GetUserId(),
            query,
            request,
            cancellationToken);

        return Results.Ok(eventsResponse);
    }
}
