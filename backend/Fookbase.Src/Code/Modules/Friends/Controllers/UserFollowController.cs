using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Friends.Controllers;

[ApiController]
[Authorize]
[Route("api/users")]
public sealed class UserFollowController(UserFollowService userFollowService) : ControllerBase
{
    [HttpPost("{userId:guid}/follow")]
    public async Task<IResult> FollowAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        await userFollowService.FollowAsync(
            User.GetUserId(),
            userId,
            cancellationToken);
        return Results.NoContent();
    }

    [HttpDelete("{userId:guid}/follow")]
    public async Task<IResult> UnfollowAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        await userFollowService.UnfollowAsync(
            User.GetUserId(),
            userId,
            cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("{userId:guid}/followers")]
    public async Task<IResult> GetFollowersAsync(
        Guid userId,
        CancellationToken cancellationToken,
        [ValidFollowCursor(ErrorMessage = "Con trỏ danh sách theo dõi không hợp lệ.")]
        string? cursor = null,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20,
        [StringLength(100)] string? search = null)
    {
        return Results.Ok(
            await userFollowService.GetFollowersAsync(
                User.GetUserId(),
                userId,
                cursor,
                limit,
                cancellationToken,
                search));
    }

    [HttpGet("{userId:guid}/following")]
    public async Task<IResult> GetFollowingAsync(
        Guid userId,
        CancellationToken cancellationToken,
        [ValidFollowCursor(ErrorMessage = "Con trỏ danh sách theo dõi không hợp lệ.")]
        string? cursor = null,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20,
        [StringLength(100)] string? search = null)
    {
        return Results.Ok(
            await userFollowService.GetFollowingAsync(
                User.GetUserId(),
                userId,
                cursor,
                limit,
                cancellationToken,
                search));
    }
}
