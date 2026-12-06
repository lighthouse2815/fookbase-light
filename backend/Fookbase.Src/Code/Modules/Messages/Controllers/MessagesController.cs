using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Messages.Controllers;

[ApiController]
[Authorize]
[Route("api/messages")]
public sealed class MessagesController(
    MessagesService messagesService,
    ConversationsService conversationsService,
    MessageReactionsService messageReactionsService) : ControllerBase
{
    [HttpPost("conversations/{userId:guid}")]
    public Task<IResult> StartDirectLegacyAsync(Guid userId, CancellationToken cancellationToken) =>
        StartDirectCoreAsync(userId, cancellationToken);

    [HttpPost("conversations/direct")]
    public Task<IResult> StartDirectAsync(CreateDirectConversationRequest request, CancellationToken cancellationToken) =>
        StartDirectCoreAsync(request.UserId, cancellationToken);

    private async Task<IResult> StartDirectCoreAsync(Guid userId, CancellationToken cancellationToken) =>
        Results.Ok(await conversationsService.GetOrCreateDirectConversationAsync(User.GetUserId(), userId, cancellationToken));

    [HttpPost("conversations/group")]
    public async Task<IResult> CreateGroupAsync(CreateGroupConversationRequest request, CancellationToken cancellationToken)
    {
        var response = await conversationsService.CreateGroupConversationAsync(User.GetUserId(), request, cancellationToken);
        return Results.Created($"/api/messages/conversations/{response.Id}", response);
    }

    [HttpGet("conversations")]
    public async Task<IResult> GetConversationsAsync([FromQuery] ConversationPageRequest request, CancellationToken cancellationToken) =>
        Results.Ok(await conversationsService.GetConversationsAsync(User.GetUserId(), request, cancellationToken));

    [HttpGet("conversations/{conversationId:guid}")]
    public async Task<IResult> GetConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
        Results.Ok(await conversationsService.GetConversationAsync(User.GetUserId(), conversationId, cancellationToken));

    [HttpPatch("conversations/{conversationId:guid}")]
    public async Task<IResult> UpdateConversationAsync(Guid conversationId, UpdateConversationRequest request, CancellationToken cancellationToken) =>
        Results.Ok(await conversationsService.UpdateConversationAsync(User.GetUserId(), conversationId, request, cancellationToken));

    [HttpGet("conversations/{conversationId:guid}/messages")]
    public async Task<IResult> GetMessagesAsync(Guid conversationId, [FromQuery] MessageHistoryRequest request, CancellationToken cancellationToken) =>
        Results.Ok(await messagesService.GetMessagesAsync(User.GetUserId(), conversationId, request.Before, request.Limit, cancellationToken));

    [HttpPost("conversations/{conversationId:guid}/messages")]
    public async Task<IResult> SendMessageAsync(Guid conversationId, SendMessageRequest request, CancellationToken cancellationToken)
    {
        var response = await messagesService.SendMessageAsync(User.GetUserId(), conversationId, request, cancellationToken);
        return Results.Created($"/api/messages/conversations/{conversationId}/messages/{response.Id}", response);
    }

    [HttpGet("conversations/{conversationId:guid}/search")]
    public async Task<IResult> SearchMessagesAsync(Guid conversationId, [FromQuery] MessageSearchRequest request, CancellationToken cancellationToken) =>
        Results.Ok(await messagesService.SearchMessagesAsync(User.GetUserId(), conversationId, request.Query, cancellationToken));

    [HttpPost("conversations/{conversationId:guid}/read")]
    public async Task<IResult> MarkConversationReadAsync(Guid conversationId, MarkConversationReadRequest request, CancellationToken cancellationToken)
    {
        await messagesService.MarkConversationReadAsync(User.GetUserId(), conversationId, request, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("conversations/{conversationId:guid}/participants")]
    public async Task<IResult> AddParticipantsAsync(Guid conversationId, AddConversationParticipantsRequest request, CancellationToken cancellationToken) =>
        Results.Ok(await conversationsService.AddParticipantsAsync(User.GetUserId(), conversationId, request, cancellationToken));

    [HttpDelete("conversations/{conversationId:guid}/participants/{userId:guid}")]
    public async Task<IResult> RemoveParticipantAsync(Guid conversationId, Guid userId, CancellationToken cancellationToken)
    {
        await conversationsService.RemoveParticipantAsync(User.GetUserId(), conversationId, userId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPatch("conversations/{conversationId:guid}/participants/{userId:guid}/role")]
    public async Task<IResult> ChangeParticipantRoleAsync(Guid conversationId, Guid userId, ChangeConversationParticipantRoleRequest request, CancellationToken cancellationToken)
    {
        await conversationsService.ChangeParticipantRoleAsync(User.GetUserId(), conversationId, userId, request, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("conversations/{conversationId:guid}/leave")]
    public async Task<IResult> LeaveConversationAsync(Guid conversationId, CancellationToken cancellationToken)
    {
        await conversationsService.LeaveConversationAsync(User.GetUserId(), conversationId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("conversations/{conversationId:guid}/transfer-ownership")]
    public async Task<IResult> TransferOwnershipAsync(Guid conversationId, TransferConversationOwnershipRequest request, CancellationToken cancellationToken)
    {
        await conversationsService.TransferOwnershipAsync(User.GetUserId(), conversationId, request, cancellationToken);
        return Results.NoContent();
    }

    [HttpPost("{messageId:guid}/reactions")]
    public async Task<IResult> SetReactionAsync(Guid messageId, SetMessageReactionRequest request, CancellationToken cancellationToken) =>
        Results.Ok(await messageReactionsService.SetReactionAsync(User.GetUserId(), messageId, request, cancellationToken));

    [HttpDelete("{messageId:guid}/reactions")]
    public async Task<IResult> RemoveReactionAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await messageReactionsService.RemoveReactionAsync(User.GetUserId(), messageId, cancellationToken);
        return Results.NoContent();
    }

    [HttpPatch("{messageId:guid}")]
    public async Task<IResult> EditMessageAsync(Guid messageId, EditMessageRequest request, CancellationToken cancellationToken) =>
        Results.Ok(await messagesService.EditMessageAsync(User.GetUserId(), messageId, request, cancellationToken));

    [HttpDelete("{messageId:guid}")]
    public async Task<IResult> DeleteMessageAsync(Guid messageId, CancellationToken cancellationToken)
    {
        await messagesService.DeleteMessageAsync(User.GetUserId(), messageId, cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("media/{mediaId:guid}/read-url")]
    public async Task<IResult> CreateMediaReadUrlAsync(Guid mediaId, CancellationToken cancellationToken) =>
        Results.Ok(await messagesService.CreateMessageMediaReadUrlAsync(User.GetUserId(), mediaId, cancellationToken));

    [HttpGet("notifications")]
    public async Task<IResult> GetUnreadNotificationsAsync([FromQuery] MessageNotificationPageRequest request, CancellationToken cancellationToken) =>
        Results.Ok(await messagesService.GetUnreadNotificationsAsync(User.GetUserId(), request.Offset, request.Limit, cancellationToken));
}
