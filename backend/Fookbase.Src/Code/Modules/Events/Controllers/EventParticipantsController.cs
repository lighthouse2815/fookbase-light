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
public sealed class EventParticipantsController(EventParticipantsService eventParticipantsService) : ControllerBase
{
    [HttpPost("{eventId:guid}/rsvp")]
    public async Task<IResult> RsvpAsync(
        Guid eventId,
        SetEventRsvpRequest setEventRsvpRequest,
        CancellationToken cancellationToken)
    {
        var eventResponse = await eventParticipantsService.RsvpAsync(
            User.GetUserId(),
            eventId,
            setEventRsvpRequest.Status,
            cancellationToken);

        return Results.Ok(eventResponse);
    }

    [HttpDelete("{eventId:guid}/rsvp")]
    public async Task<IResult> RemoveRsvpAsync(
        Guid eventId,
        CancellationToken cancellationToken)
    {
        await eventParticipantsService.RemoveRsvpAsync(
            User.GetUserId(),
            eventId,
            cancellationToken);

        return Results.NoContent();
    }

    [HttpGet("{eventId:guid}/participants")]
    public async Task<IResult> GetParticipantsAsync(
        Guid eventId,
        CancellationToken cancellationToken,
        [Range(0, 10_000, ErrorMessage = "Vị trí bắt đầu phải từ {1} đến {2}.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        var eventParticipantsResponse = await eventParticipantsService.ParticipantsAsync(
            User.GetUserId(),
            eventId,
            offset,
            limit,
            cancellationToken);

        return Results.Ok(eventParticipantsResponse);
    }
}
