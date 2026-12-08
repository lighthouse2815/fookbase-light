using System.Security.Claims;
using Fookbase.Api.Modules.AdminAudit.Common;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Identity.Controllers;

[ApiController]
[Route("api/auth/sessions")]
public sealed class SessionsController(
    AuthSessionService authSessionService) : ControllerBase
{
    [HttpGet]
    [Authorize]
    public async Task<IResult> GetSessionsAsync(
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        Guid.TryParse(User.FindFirstValue("sid"), out var sessionId);

        var result = await authSessionService.GetSessionsAsync(
            userId,
            sessionId == Guid.Empty ? null : sessionId,
            cancellationToken);

        return Results.Ok(result);
    }

    [HttpDelete("{sessionId:guid}")]
    [AdminAudit]
    [Authorize]
    public async Task<IResult> RevokeSessionAsync(
        Guid sessionId,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await authSessionService.RevokeSessionAsync(
            userId,
            sessionId,
            DateTimeOffset.UtcNow,
            cancellationToken);

        return Results.NoContent();
    }

    [HttpPost("revoke-others")]
    [AdminAudit]
    [Authorize]
    public async Task<IResult> RevokeOtherSessionsAsync(
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        Guid.TryParse(User.FindFirstValue("sid"), out var currentSessionId);

        await authSessionService.RevokeOtherSessionsAsync(
            userId,
            currentSessionId == Guid.Empty ? null : currentSessionId,
            DateTimeOffset.UtcNow,
            cancellationToken);

        return Results.NoContent();
    }
}
