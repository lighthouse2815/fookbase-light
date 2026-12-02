using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.AdminAudit.Common;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Fookbase.Api.Modules.Identity.Controllers;

[ApiController]
[Route("api/auth/password")]
public sealed class PasswordController(
    AccountSecurityService accountSecurityService) : ControllerBase
{
    [HttpPost("forgot")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-password-recovery")]
    public async Task<IResult> RequestPasswordResetAsync(
        [FromBody] ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        await accountSecurityService.RequestPasswordResetAsync(request, cancellationToken);

        return Results.Ok(ApiResponse.Success(HttpContext));
    }

    [HttpPost("reset")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-password-recovery")]
    public async Task<IResult> ResetPasswordAsync(
        [FromBody] ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var webTransport = string.Equals(
            Request.Headers[IdentityModuleConstants.AuthenticationCookie.TransportHeader].ToString(),
            IdentityModuleConstants.AuthenticationCookie.WebTransport,
            StringComparison.OrdinalIgnoreCase);
        Guid? currentUserId = null;
        Guid? currentSessionId = null;
        if (webTransport && User.Identity?.IsAuthenticated == true &&
            Guid.TryParse(User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId) &&
            Guid.TryParse(User.FindFirstValue("sid"), out var sessionId))
        {
            currentUserId = userId;
            currentSessionId = sessionId;
        }

        var sessionPreserved = await accountSecurityService.ResetPasswordAsync(
            request, currentUserId, currentSessionId, cancellationToken);

        return sessionPreserved
            ? Results.Ok(ApiResponse.Success(new { sessionPreserved }, HttpContext))
            : Results.Ok(ApiResponse.Success(HttpContext));
    }

    [HttpPost("change")]
    [AdminAudit]
    [Authorize]
    public async Task<IResult> ChangePasswordAsync(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var result = await accountSecurityService.ChangePasswordAsync(
            userId, request, Request.Headers.UserAgent.ToString(), cancellationToken);

        return Results.Ok(ApiResponse.Success(AuthenticationCookie.Present(HttpContext, result), HttpContext));
    }
}
