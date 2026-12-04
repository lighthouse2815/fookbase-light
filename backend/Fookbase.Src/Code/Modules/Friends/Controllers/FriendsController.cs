using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Mappers;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Friends.Controllers;

[ApiController]
[Authorize]
[Route("api/friends")]
public sealed class FriendsController(
    NotificationService notificationService,
    RelationshipQueryService relationshipQueryService,
    FriendSuggestionService friendSuggestionService) : ControllerBase
{
    [HttpGet("notifications/unread")]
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

    [HttpPost("notifications/{notificationId:guid}/read")]
    public async Task<IResult> MarkNotificationReadAsync(
        Guid notificationId,
        CancellationToken cancellationToken)
    {
        if (!await notificationService.MarkFriendRequestNotificationReadAsync(
                User.GetUserId(), notificationId, cancellationToken))
        {
            throw new BusinessException(FriendsOperationErrors.NOTIFICATION_NOT_FOUND);
        }

        return Results.NoContent();
    }

    [HttpGet("status/{userId:guid}")]
    public async Task<IResult> GetStatusAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        return Results.Ok(
            await relationshipQueryService.GetStatusAsync(
                User.GetUserId(),
                userId,
                cancellationToken));
    }

    [HttpGet("suggestions")]
    public async Task<IResult> GetSuggestionsAsync(
        CancellationToken cancellationToken,
        [ValidFriendSuggestionCursor(ErrorMessage = "Con trỏ gợi ý kết bạn không hợp lệ.")]
        string? cursor = null,
        [Range(1, 50, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        [FriendSuggestionPageLimit]
        int? limit = null)
    {
        return Results.Ok(
            await friendSuggestionService.GetSuggestionsAsync(
                User.GetUserId(),
                cursor,
                limit,
                cancellationToken));
    }
}
