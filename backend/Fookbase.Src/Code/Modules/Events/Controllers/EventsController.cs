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
        CancellationToken cancellationToken,
        [Range(0, 10_000, ErrorMessage = "Vị trí bắt đầu phải từ {1} đến {2}.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        var eventsResponse = await eventsService.GetMineAsync(
            User.GetUserId(),
            offset,
            limit,
            cancellationToken);

        return Results.Ok(eventsResponse);
    }

    [HttpGet("upcoming")]
    public async Task<IResult> GetUpcomingAsync(
        CancellationToken cancellationToken,
        [Range(0, 10_000, ErrorMessage = "Vị trí bắt đầu phải từ {1} đến {2}.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        var eventsResponse = await eventsService.UpcomingAsync(
            User.GetUserId(),
            offset,
            limit,
            cancellationToken);

        return Results.Ok(eventsResponse);
    }

    [HttpGet("discover")]
    public async Task<IResult> DiscoverAsync(
        CancellationToken cancellationToken,
        [Range(0, 10_000, ErrorMessage = "Vị trí bắt đầu phải từ {1} đến {2}.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20,
        string? query = null)
    {
        var eventsResponse = await eventsService.DiscoverAsync(
            User.GetUserId(),
            query,
            offset,
            limit,
            cancellationToken);

        return Results.Ok(eventsResponse);
    }
}
