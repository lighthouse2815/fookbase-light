using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Messages.Controllers;

[ApiController]
[Authorize]
[Route("api/messages")]
public sealed class ConversationParticipantsController(ConversationParticipantsService conversationParticipantsService) : ControllerBase
{
    [HttpPost("conversations/{conversationId:guid}/read")]
    public async Task<IResult> MarkConversationReadAsync(
        Guid conversationId,
        MarkConversationReadRequest request,
        CancellationToken cancellationToken)
    {
        await conversationParticipantsService.MarkConversationReadAsync(
            User.GetUserId(),
            conversationId,
            request,
            cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("conversations/{conversationId:guid}/participants")]
    public async Task<IResult> AddParticipantsAsync(
        Guid conversationId,
        AddConversationParticipantsRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await conversationParticipantsService.AddParticipantsAsync(
            User.GetUserId(),
            conversationId,
            request,
            cancellationToken));

    [HttpDelete("conversations/{conversationId:guid}/participants/{userId:guid}")]
    public async Task<IResult> RemoveParticipantAsync(
        Guid conversationId,
        Guid userId,
        CancellationToken cancellationToken)
    {
        await conversationParticipantsService.RemoveParticipantAsync(
            User.GetUserId(),
            conversationId,
            userId,
            cancellationToken);
        return Results.NoContent();
    }

    [HttpPatch("conversations/{conversationId:guid}/participants/{userId:guid}/role")]
    public async Task<IResult> ChangeParticipantRoleAsync(
        Guid conversationId,
        Guid userId,
        ChangeConversationParticipantRoleRequest request,
        CancellationToken cancellationToken)
    {
        await conversationParticipantsService.ChangeParticipantRoleAsync(
            User.GetUserId(),
            conversationId,
            userId,
            request,
            cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("conversations/{conversationId:guid}/leave")]
    public async Task<IResult> LeaveConversationAsync(
        Guid conversationId,
        CancellationToken cancellationToken)
    {
        await conversationParticipantsService.LeaveConversationAsync(
            User.GetUserId(),
            conversationId,
            cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("conversations/{conversationId:guid}/transfer-ownership")]
    public async Task<IResult> TransferOwnershipAsync(
        Guid conversationId,
        TransferConversationOwnershipRequest request,
        CancellationToken cancellationToken)
    {
        await conversationParticipantsService.TransferOwnershipAsync(
            User.GetUserId(),
            conversationId,
            request,
            cancellationToken);
        return Results.NoContent();
    }
}
