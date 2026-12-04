using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Friends.Controllers;

[ApiController]
[Authorize]
[Route("api/friends")]
public sealed class FriendshipController(FriendshipService friendshipService) : ControllerBase
{
    [HttpGet]
    public async Task<IResult> GetFriendsAsync(
        CancellationToken cancellationToken,
        [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20,
        [StringLength(100)] string? search = null)
    {
        return Results.Ok(
            await friendshipService.GetFriendsAsync(
                User.GetUserId(),
                offset,
                limit,
                cancellationToken,
                search));
    }

    [HttpGet("/api/users/{userId:guid}/friends")]
    public async Task<IResult> GetVisibleFriendsAsync(
        Guid userId,
        CancellationToken cancellationToken,
        [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20,
        [StringLength(100)] string? search = null)
    {
        return Results.Ok(
            await friendshipService.GetVisibleFriendsAsync(
                User.GetUserId(),
                userId,
                offset,
                limit,
                cancellationToken,
                search));
    }

    [HttpGet("mutual/{userId:guid}")]
    public async Task<IResult> GetMutualFriendsAsync(
        Guid userId,
        CancellationToken cancellationToken,
        [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20,
        [StringLength(100)] string? search = null)
    {
        return Results.Ok(
            await friendshipService.GetMutualFriendsAsync(
                User.GetUserId(),
                userId,
                offset,
                limit,
                cancellationToken,
                search));
    }

    [HttpDelete("{userId:guid}")]
    public async Task<IResult> UnfriendAsync(Guid userId, CancellationToken cancellationToken)
    {
        await friendshipService.UnfriendAsync(
            User.GetUserId(),
            userId,
            cancellationToken);
        return Results.NoContent();
    }
}
