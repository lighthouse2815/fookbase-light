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
[Route("api/auth")]
public sealed class TwoFactorController(
    AuthenticationService authenticationService,
    AccountSecurityService accountSecurityService) : ControllerBase
{
    [HttpPost("2fa/verify")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IResult> VerifyTwoFactorAsync(
        [FromBody] TwoFactorVerifyRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authenticationService.VerifyTwoFactorAsync(
            request, Request.Headers.UserAgent.ToString(), cancellationToken);
        return Results.Ok(ApiResponse.Success(AuthenticationCookie.Present(HttpContext, result), HttpContext));
    }

    [HttpGet("security")]
    [Authorize]
    public async Task<IResult> GetSecurityAsync(
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var result = await accountSecurityService.GetSecurityAsync(userId, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }

    [HttpPost("2fa/setup")]
    [AdminAudit]
    [Authorize]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> SetupTwoFactorAsync(
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var result = await accountSecurityService.SetupTwoFactorAsync(userId, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }

    [HttpPost("2fa/enable")]
    [AdminAudit]
    [Authorize]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> EnableTwoFactorAsync(
        [FromBody] TwoFactorCodeRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var result = await accountSecurityService.EnableTwoFactorAsync(userId, request.Code, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }

    [HttpPost("2fa/disable")]
    [AdminAudit]
    [Authorize]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> DisableTwoFactorAsync(
        [FromBody] DisableTwoFactorRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        await accountSecurityService.DisableTwoFactorAsync(userId, request.CurrentPassword, cancellationToken);
        AuthenticationCookie.Clear(HttpContext);
        return Results.Ok(ApiResponse.Success(HttpContext));
    }

    [HttpPost("2fa/recovery-codes/regenerate")]
    [AdminAudit]
    [Authorize]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> RegenerateRecoveryCodesAsync(
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        var result = await accountSecurityService.RegenerateRecoveryCodesAsync(userId, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }
}
