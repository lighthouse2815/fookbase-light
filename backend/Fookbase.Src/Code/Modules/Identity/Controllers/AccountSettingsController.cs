using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Fookbase.Api.Modules.Identity.Controllers;

[ApiController]
[Authorize]
[Route("api/auth/account")]
public sealed class AccountSettingsController(AccountSettingsService accountSettingsService) : ControllerBase
{
    [HttpPatch("username")]
    public async Task<IResult> ChangeUsernameAsync(
        ChangeUsernameRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.ChangeUsernameAsync(
            User.GetUserId(),
            request,
            cancellationToken);

        return Results.Ok(result);
    }

    [HttpPost("email/change")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> StartEmailChangeAsync(
        StartEmailChangeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.StartEmailChangeAsync(
            User.GetUserId(),
            request,
            cancellationToken);

        return Results.Ok(result);
    }

    [HttpPost("phone/change")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> StartPhoneChangeAsync(
        StartPhoneChangeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.StartPhoneChangeAsync(
            User.GetUserId(),
            request,
            cancellationToken);

        return Results.Ok(result);
    }

    [HttpPost("{field}/remove")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> StartContactRemovalAsync(
        string field,
        CancellationToken cancellationToken)
    {
        if (field is not ("email" or "phone")) return Results.NotFound();

        var kind = field == "email" ? ContactKind.EMAIL : ContactKind.PHONE;
        var result = await accountSettingsService.StartContactRemovalAsync(
            User.GetUserId(),
            kind,
            cancellationToken);

        return Results.Ok(result);
    }

    [HttpPost("contact-change/verify-current")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> VerifyCurrentContactAsync(
        VerifyContactChangeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.VerifyCurrentContactAsync(
            User.GetUserId(),
            request,
            cancellationToken);

        return Results.Ok(result);
    }

    [HttpPost("contact-change/confirm")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> ConfirmContactChangeAsync(
        VerifyContactChangeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.ConfirmContactChangeAsync(
            User.GetUserId(),
            request,
            cancellationToken);

        return Results.Ok(result);
    }
}
