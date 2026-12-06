using Fookbase.Api.Modules.Ai.DTOs.Requests;
using Fookbase.Api.Modules.Ai.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Fookbase.Api.Modules.Ai.Controllers;

[ApiController]
[Authorize]
[Route("api/ai")]
[EnableRateLimiting("ai-chat")]
public sealed class AiChatController(AiChatService aiChatService) : ControllerBase
{
    [HttpPost("chat")]
    public async Task<IResult> ChatAsync(
        AiChatRequest request,
        CancellationToken cancellationToken)
    {
        _ = User.GetUserId();
        return Results.Ok(await aiChatService.ChatAsync(request, cancellationToken));
    }
}
