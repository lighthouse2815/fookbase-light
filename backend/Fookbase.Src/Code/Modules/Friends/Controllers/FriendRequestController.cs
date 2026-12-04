using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Friends.Controllers;

[ApiController]
[Authorize]
[Route("api/friends/requests")]
public sealed class FriendRequestController(FriendRequestService friendRequestService) : ControllerBase
{
    [HttpPost("{userId:guid}")]
    public async Task<IResult> SendRequestAsync(Guid userId, CancellationToken cancellationToken)
    {
        var request = await friendRequestService.SendRequestAsync(
            User.GetUserId(),
            userId,
            cancellationToken);
        return Results.Created($"/api/friends/requests/{request.Id}", request);
    }

    [HttpPost("{requestId:guid}/accept")]
    public async Task<IResult> AcceptRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        return Results.Ok(
            await friendRequestService.AcceptRequestAsync(
                User.GetUserId(),
                requestId,
                cancellationToken));
    }

    [HttpPost("{requestId:guid}/decline")]
    public async Task<IResult> DeclineRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await friendRequestService.DeclineRequestAsync(
            User.GetUserId(),
            requestId,
            cancellationToken);
        return Results.NoContent();
    }

    [HttpDelete("{requestId:guid}")]
    public async Task<IResult> CancelRequestAsync(Guid requestId, CancellationToken cancellationToken)
    {
        await friendRequestService.CancelRequestAsync(
            User.GetUserId(),
            requestId,
            cancellationToken);
        return Results.NoContent();
    }

    [HttpGet("incoming")]
    public async Task<IResult> GetIncomingRequestsAsync(
        CancellationToken cancellationToken,
        [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        return Results.Ok(
            await friendRequestService.GetIncomingRequestsAsync(
                User.GetUserId(),
                offset,
                limit,
                cancellationToken));
    }

    [HttpGet("outgoing")]
    public async Task<IResult> GetOutgoingRequestsAsync(
        CancellationToken cancellationToken,
        [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
        int offset = 0,
        [Range(1, 100, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        return Results.Ok(
            await friendRequestService.GetOutgoingRequestsAsync(
                User.GetUserId(),
                offset,
                limit,
                cancellationToken));
    }
}
