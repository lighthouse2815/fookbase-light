using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Friends.Controllers;

[ApiController]
[Authorize]
[Route("api/friends/blocks")]
public sealed class UserBlockController(UserBlockService userBlockService) : ControllerBase
{
    [HttpGet]
    public async Task<IResult> GetBlockedUsersAsync(
        CancellationToken cancellationToken,
        [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        return Results.Ok(
            await userBlockService.GetBlockedUsersAsync(
                User.GetUserId(),
                offset,
                limit,
                cancellationToken));
    }

    [HttpPost("{userId:guid}")]
    public async Task<IResult> BlockAsync(Guid userId, CancellationToken cancellationToken)
    {
        await userBlockService.BlockAsync(
            User.GetUserId(),
            userId,
            cancellationToken);
        return Results.NoContent();
    }

    [HttpDelete("{userId:guid}")]
    public async Task<IResult> UnblockAsync(Guid userId, CancellationToken cancellationToken)
    {
        await userBlockService.UnblockAsync(
            User.GetUserId(),
            userId,
            cancellationToken);
        return Results.NoContent();
    }
}
