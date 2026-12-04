using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Friends.Controllers;

[ApiController]
[Authorize]
[Route("api/friends")]
public sealed class FriendSuggestionController(
    FriendSuggestionService friendSuggestionService) : ControllerBase
{
    [HttpGet("suggestions")]
    public async Task<IResult> GetSuggestionsAsync(
        CancellationToken cancellationToken,
        [Range(0, int.MaxValue, ErrorMessage = "Vị trí bắt đầu phải không âm.")]
        int offset = 0,
        [Range(1, 50, ErrorMessage = "Số kết quả phải từ {1} đến {2}.")]
        int limit = 20)
    {
        return Results.Ok(
            await friendSuggestionService.GetSuggestionsAsync(
                User.GetUserId(),
                offset,
                limit,
                cancellationToken));
    }
}
