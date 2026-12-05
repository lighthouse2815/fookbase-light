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
public sealed class EventInvitationsController(EventInvitationsService eventInvitationsService) : ControllerBase
{
    [HttpPost("{eventId:guid}/invites")]
    public async Task<IResult> InviteAsync(
        Guid eventId,
        CreateEventInvitationRequest createEventInvitationRequest,
        CancellationToken cancellationToken)
    {
        var eventInvitationResponse = await eventInvitationsService.InviteAsync(
            User.GetUserId(),
            eventId,
            createEventInvitationRequest.UserId,
            cancellationToken);

        return Results.Created(
            $"/api/events/invitations/{eventInvitationResponse.Id}",
            eventInvitationResponse);
    }

    [HttpPost("invitations/{invitationId:guid}/accept")]
    public async Task<IResult> AcceptInvitationAsync(
        Guid invitationId,
        CancellationToken cancellationToken)
    {
        var eventInvitationResponse = await eventInvitationsService.RespondInviteAsync(
            User.GetUserId(),
            invitationId,
            true,
            cancellationToken);

        return Results.Ok(eventInvitationResponse);
    }

    [HttpPost("invitations/{invitationId:guid}/decline")]
    public async Task<IResult> DeclineInvitationAsync(
        Guid invitationId,
        CancellationToken cancellationToken)
    {
        var eventInvitationResponse = await eventInvitationsService.RespondInviteAsync(
            User.GetUserId(),
            invitationId,
            false,
            cancellationToken);

        return Results.Ok(eventInvitationResponse);
    }

    [HttpGet("invitations/mine")]
    public async Task<IResult> GetInvitationsAsync(
        CancellationToken cancellationToken,
        [Range(0, 10_000, ErrorMessage = "Vị trí bắt đầu phải từ {1} đến {2}.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        var eventInvitationsResponse = await eventInvitationsService.GetInvitationsAsync(
            User.GetUserId(),
            offset,
            limit,
            cancellationToken);

        return Results.Ok(eventInvitationsResponse);
    }
}
