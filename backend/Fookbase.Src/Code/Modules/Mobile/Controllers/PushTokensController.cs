using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Mobile.DTOs.Requests;
using Fookbase.Api.Modules.Mobile.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Mobile.Controllers;

[ApiController]
[Authorize]
[Route("api/notifications/push-tokens")]
public sealed class PushTokensController(PushNotificationService pushNotificationService) : ControllerBase
{
    [HttpPost("zola")]
    [HttpPost("mobile")]
    public async Task<IResult> RegisterPushTokenAsync(
        PushTokenRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserIdOrNull() is not Guid userId)
        {
            return Results.Unauthorized();
        }

        await pushNotificationService.RegisterDeviceAsync(userId, request.Token, cancellationToken);
        return Results.NoContent();
    }

    [HttpDelete("zola")]
    [HttpDelete("mobile")]
    public async Task<IResult> UnregisterPushTokenAsync(
        PushTokenRequest request,
        CancellationToken cancellationToken)
    {
        if (User.GetUserIdOrNull() is not Guid userId)
        {
            return Results.Unauthorized();
        }

        await pushNotificationService.UnregisterDeviceAsync(userId, request.Token, cancellationToken);
        return Results.NoContent();
    }
}
