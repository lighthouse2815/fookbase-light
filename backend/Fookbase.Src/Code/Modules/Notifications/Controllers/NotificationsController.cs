using System.ComponentModel.DataAnnotations;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Mappers;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Notifications.DTOs.Requests;
using Fookbase.Api.Modules.Notifications.DTOs.Responses;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Shared.ErrorHandling;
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
            : NotFound(new { code = ErrorCode.NOTIFICATION_NOT_FOUND.Code });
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

    [HttpGet("/api/friends/notifications/unread")]
    public async Task<IResult> GetUnreadNotificationsAsync(
        CancellationToken cancellationToken,
        [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        var (items, total) = await notificationService.GetUnreadFriendRequestNotificationsAsync(
            User.GetUserId(), offset, limit, cancellationToken);
        return Results.Ok(new PagedResponse<FriendNotificationResponse>(
            items.Select(FriendNotificationMapper.ToNotificationResponse).ToList(),
            offset,
            limit,
            total));
    }

    [HttpPost("/api/friends/notifications/{notificationId:guid}/read")]
    public async Task<IResult> MarkNotificationReadAsync(
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        if (!await notificationService.MarkFriendRequestNotificationReadAsync(
                User.GetUserId(), notificationId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.NOTIFICATION_NOT_FOUND);
        }

        return Results.NoContent();
    }

    [HttpPost("push-tokens/zola")]
    [HttpPost("push-tokens/mobile")]
    public async Task<IActionResult> RegisterPushTokenAsync(
        PushTokenRequest request,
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
        PushTokenRequest request,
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
