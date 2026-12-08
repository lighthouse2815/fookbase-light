using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Fookbase.Api.Modules.Identity.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class AuthenticationController(
    AuthenticationService authenticationService,
    UserAccountService userAccountService) : ControllerBase
{
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IResult> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authenticationService.LoginAsync(
            request,
            Request.Headers.UserAgent.ToString(),
            cancellationToken);

        return Results.Ok(AuthenticationCookie.Present(HttpContext, result));
    }

    [HttpPost("refresh")]
    [AllowAnonymous]
    public async Task<IResult> RefreshAsync(
        RefreshRequest request,
        CancellationToken cancellationToken)
    {
        var result = await authenticationService.RefreshAsync(
            request,
            AuthenticationCookie.ReadRefreshToken(Request),
            cancellationToken);

        return Results.Ok(AuthenticationCookie.Present(HttpContext, result));
    }

    [HttpPost("logout")]
    [Authorize]
    public async Task<IResult> LogoutAsync(
        LogoutRequest request,
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        await authenticationService.LogoutAsync(
            userId,
            request,
            AuthenticationCookie.ReadRefreshToken(Request),
            cancellationToken);

        AuthenticationCookie.Clear(HttpContext);

        return Results.NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    public async Task<IResult> GetCurrentUserAsync(
        CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();

        var result = await userAccountService.GetCurrentUserAsync(
            userId,
            cancellationToken);

        return Results.Ok(result);
    }
}
