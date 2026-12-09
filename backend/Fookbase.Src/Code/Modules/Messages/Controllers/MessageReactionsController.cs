using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Messages.Controllers;

[ApiController]
[Authorize]
[Route("api/messages")]
public sealed class MessageReactionsController(MessageReactionsService messageReactionsService) : ControllerBase
{
    [HttpPost("{messageId:guid}/reactions")]
    public async Task<IResult> SetReactionAsync(
        Guid messageId,
        SetMessageReactionRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await messageReactionsService.SetReactionAsync(
            User.GetUserId(),
            messageId,
            request,
            cancellationToken));

    [HttpDelete("{messageId:guid}/reactions")]
    public async Task<IResult> RemoveReactionAsync(
        Guid messageId,
        CancellationToken cancellationToken)
    {
        await messageReactionsService.RemoveReactionAsync(
            User.GetUserId(),
            messageId,
            cancellationToken);
        return Results.NoContent();
    }
}
