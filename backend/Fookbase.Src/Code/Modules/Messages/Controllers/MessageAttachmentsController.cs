using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Messages.Controllers;

[ApiController]
[Authorize]
[Route("api/messages")]
public sealed class MessageAttachmentsController(MessageAttachmentsService messageAttachmentsService) : ControllerBase
{
    [HttpGet("media/{mediaId:guid}/read-url")]
    public async Task<IResult> CreateMediaReadUrlAsync(
        Guid mediaId,
        CancellationToken cancellationToken) =>
        Results.Ok(await messageAttachmentsService.CreateMessageMediaReadUrlAsync(
            User.GetUserId(),
            mediaId,
            cancellationToken));
}
