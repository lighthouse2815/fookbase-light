using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Messages.Controllers;

[ApiController]
[Authorize]
[Route("api/messages")]
public sealed class MessagesController(MessagesService messagesService) : ControllerBase
{
    [HttpGet("conversations/{conversationId:guid}/messages")]
    public async Task<IResult> GetMessagesAsync(
        Guid conversationId,
        [FromQuery] MessagePageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await messagesService.GetMessagesAsync(
            User.GetUserId(),
            conversationId,
            request,
            cancellationToken));

    [HttpPost("conversations/{conversationId:guid}/messages")]
    public async Task<IResult> SendMessageAsync(
        Guid conversationId,
        SendMessageRequest request,
        CancellationToken cancellationToken)
    {
        var response = await messagesService.SendMessageAsync(
            User.GetUserId(),
            conversationId,
            request,
            cancellationToken);
        return Results.Created(
            $"/api/messages/conversations/{conversationId}/messages/{response.Id}",
            response);
    }

    [HttpGet("conversations/{conversationId:guid}/search")]
    public async Task<IResult> SearchMessagesAsync(
        Guid conversationId,
        [FromQuery] MessageSearchRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await messagesService.SearchMessagesAsync(
            User.GetUserId(),
            conversationId,
            request,
            cancellationToken));

    [HttpPatch("{messageId:guid}")]
    public async Task<IResult> EditMessageAsync(
        Guid messageId,
        EditMessageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await messagesService.EditMessageAsync(
            User.GetUserId(),
            messageId,
            request,
            cancellationToken));

    [HttpDelete("{messageId:guid}")]
    public async Task<IResult> DeleteMessageAsync(
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await messagesService.DeleteMessageAsync(
            User.GetUserId(),
            messageId,
            cancellationToken);
        return Results.NoContent();
    }
}
