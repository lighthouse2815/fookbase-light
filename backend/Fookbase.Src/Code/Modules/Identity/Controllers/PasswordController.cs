using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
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
    PasswordService passwordService) : ControllerBase
{
    [HttpPost("forgot")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-password-recovery")]
    public async Task<IResult> StartPasswordResetAsync(
        ForgotPasswordRequest request,
        CancellationToken cancellationToken)
    {
        await passwordService.StartPasswordResetAsync(
            request,
            cancellationToken);

        return Results.NoContent();
    }

    [HttpPost("verify-code")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-password-recovery")]
    public async Task<IResult> VerifyPasswordResetCodeAsync(
        VerifyPasswordResetCodeRequest request,
        CancellationToken cancellationToken)
    {
        var token = await passwordService.VerifyPasswordResetCodeAsync(request, cancellationToken);
        return Results.Ok(new { token });
    }

    [HttpPost("reset")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-password-recovery")]
    public async Task<IResult> ResetPasswordAsync(
        ResetPasswordRequest request,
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

        var sessionPreserved = await passwordService.ResetPasswordAsync(
            request,
            currentUserId,
            currentSessionId,
            cancellationToken);

        return sessionPreserved
            ? Results.Ok(new { sessionPreserved })
            : Results.NoContent();
    }

    [HttpPost("change")]
    [AdminAudit]
    [Authorize]
    public async Task<IResult> ChangePasswordAsync(
        ChangePasswordRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var result = await passwordService.ChangePasswordAsync(
            userId,
            request,
            Request.Headers.UserAgent.ToString(),
            cancellationToken);

        return Results.Ok(AuthenticationCookie.Present(HttpContext, result));
    }
}
