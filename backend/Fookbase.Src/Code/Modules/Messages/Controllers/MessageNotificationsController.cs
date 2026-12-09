using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Messages.DTOs.Requests;
using Fookbase.Api.Modules.Messages.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Messages.Controllers;

[ApiController]
[Authorize]
[Route("api/messages")]
public sealed class MessageNotificationsController(MessageNotificationsService messageNotificationsService) : ControllerBase
{
    [HttpGet("notifications")]
    public async Task<IResult> GetUnreadNotificationsAsync(
        [FromQuery] MessagePageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await messageNotificationsService.GetUnreadNotificationsAsync(
            User.GetUserId(),
            request,
            cancellationToken));
}
