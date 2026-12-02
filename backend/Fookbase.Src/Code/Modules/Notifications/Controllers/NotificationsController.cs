using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Fookbase.Api.Modules.Notifications.DTOs.Requests;
using Fookbase.Api.Modules.Notifications.DTOs.Responses;
using Fookbase.Api.Modules.Notifications.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Notifications.Controllers;

[ApiController]
[Authorize]
[Route("api/notifications")]
public sealed class NotificationsController(
    NotificationService notificationService,
    PushNotificationService pushNotificationService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetNotificationsAsync(
        [FromQuery] NotificationPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Unauthorized();
        }

        return Ok(await notificationService.GetNotificationsAsync(userId, request.Before, request.Limit, cancellationToken));
    }

    [HttpGet("unread-count")]
    public async Task<IActionResult> GetUnreadCountAsync(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Unauthorized();
        }

        return Ok(new NotificationCountResponse(
            await notificationService.GetUnreadCountAsync(userId, cancellationToken)));
    }

    [HttpPost("{notificationId:guid}/read")]
    public async Task<IActionResult> MarkReadAsync(Guid notificationId, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Unauthorized();
        }

        return await notificationService.MarkReadAsync(userId, notificationId, cancellationToken)
            ? NoContent()
            : NotFound(new { code = "notification_not_found" });
    }

    [HttpPost("read-all")]
    public async Task<IActionResult> MarkAllReadAsync(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Unauthorized();
        }

        await notificationService.MarkAllReadAsync(userId, cancellationToken);
        return NoContent();
    }

    [HttpPost("push-tokens/zola")]
    [HttpPost("push-tokens/mobile")]
    public async Task<IActionResult> RegisterPushTokenAsync(
        [FromBody] PushTokenRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Unauthorized();
        }

        await pushNotificationService.RegisterZolaDeviceAsync(userId, request.Token, cancellationToken);
        return NoContent();
    }

    [HttpDelete("push-tokens/zola")]
    [HttpDelete("push-tokens/mobile")]
    public async Task<IActionResult> UnregisterPushTokenAsync(
        [FromBody] PushTokenRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Unauthorized();
        }

        await pushNotificationService.UnregisterZolaDeviceAsync(userId, request.Token, cancellationToken);
        return NoContent();
    }

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out userId);
}
