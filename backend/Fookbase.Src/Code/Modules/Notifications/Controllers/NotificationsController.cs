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
public sealed class NotificationsController(NotificationService notificationService) : ControllerBase
{
    [HttpGet]
    public async Task<IResult> GetNotificationsAsync(
        [FromQuery] NotificationPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Results.Unauthorized();
        }

        return Results.Ok(await notificationService.GetNotificationsAsync(
            userId,
            request.Before,
            request.Limit,
            request.EntityType,
            cancellationToken));
    }

    [HttpGet("unread-count")]
    public async Task<IResult> GetUnreadCountAsync(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Results.Unauthorized();
        }

        return Results.Ok(new NotificationCountResponse(
            await notificationService.GetUnreadCountAsync(userId, cancellationToken)));
    }

    [HttpPost("{notificationId:guid}/read")]
    public async Task<IResult> MarkReadAsync(Guid notificationId, CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Results.Unauthorized();
        }

        return await notificationService.MarkReadAsync(userId, notificationId, cancellationToken)
            ? Results.NoContent()
            : Results.NotFound(new { code = ErrorCode.NOTIFICATION_NOT_FOUND.Code });
    }

    [HttpPost("read-all")]
    public async Task<IResult> MarkAllReadAsync(CancellationToken cancellationToken)
    {
        if (!TryGetUserId(User, out var userId))
        {
            return Results.Unauthorized();
        }

        await notificationService.MarkAllReadAsync(userId, cancellationToken);
        return Results.NoContent();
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

    private static bool TryGetUserId(ClaimsPrincipal principal, out Guid userId) =>
        Guid.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out userId);
}
