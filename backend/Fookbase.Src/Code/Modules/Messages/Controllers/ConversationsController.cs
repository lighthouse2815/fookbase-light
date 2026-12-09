using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Messages.Controllers;

[ApiController]
[Authorize]
[Route("api/messages")]
public sealed class ConversationsController(ConversationsService conversationsService) : ControllerBase
{
    [HttpPost("conversations/{userId:guid}")]
    public Task<IResult> StartDirectLegacyAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        StartDirectAsync(
            new CreateDirectConversationRequest(userId),
            cancellationToken);

    [HttpPost("conversations/direct")]
    public async Task<IResult> StartDirectAsync(
        CreateDirectConversationRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await conversationsService.GetOrCreateDirectConversationAsync(
            User.GetUserId(),
            request,
            cancellationToken));

    [HttpPost("conversations/group")]
    public async Task<IResult> CreateGroupAsync(
        CreateGroupConversationRequest request,
        CancellationToken cancellationToken)
    {
        var response = await conversationsService.CreateGroupConversationAsync(
            User.GetUserId(),
            request,
            cancellationToken);
        return Results.Created(
            $"/api/messages/conversations/{response.Id}",
            response);
    }

    [HttpGet("conversations")]
    public async Task<IResult> GetConversationsAsync(
        [FromQuery] MessagePageRequest request,
        CancellationToken cancellationToken,
        [FromQuery] bool includeArchived = false,
        [FromQuery(Name = "q")]
        [TrimmedStringLength(120, ErrorMessage = "Từ khóa tìm kiếm không được vượt quá {1} ký tự.")]
        string? query = null) =>
        Results.Ok(await conversationsService.GetConversationsAsync(
            User.GetUserId(),
            request,
            includeArchived,
            query,
            cancellationToken));

    [HttpGet("conversations/{conversationId:guid}")]
    public async Task<IResult> GetConversationAsync(
        Guid conversationId,
        CancellationToken cancellationToken) =>
        Results.Ok(await conversationsService.GetConversationAsync(
            User.GetUserId(),
            conversationId,
            cancellationToken));

    [HttpPatch("conversations/{conversationId:guid}")]
    public async Task<IResult> UpdateConversationAsync(
        Guid conversationId,
        UpdateConversationRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await conversationsService.UpdateConversationAsync(
            User.GetUserId(),
            conversationId,
            request,
            cancellationToken));
}
