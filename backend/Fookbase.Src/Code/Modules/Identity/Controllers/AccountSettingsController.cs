using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.Services;
using Fookbase.Api.Shared.Common;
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
    public async Task<IResult> ChangeUsernameAsync(ChangeUsernameRequest request, CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.ChangeUsernameAsync(User.GetUserId(), request.Username, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }

    [HttpPost("email/change")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> StartEmailChangeAsync(StartEmailChangeRequest request, CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.StartContactChangeAsync(
            User.GetUserId(), ContactKind.EMAIL, request.Email, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }

    [HttpPost("phone/change")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> StartPhoneChangeAsync(StartPhoneChangeRequest request, CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.StartContactChangeAsync(
            User.GetUserId(), ContactKind.PHONE, request.PhoneNumber, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }

    [HttpPost("{field}/remove")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> StartContactRemovalAsync(string field, CancellationToken cancellationToken)
    {
        if (field is not ("email" or "phone")) return Results.NotFound();
        var kind = field == "email" ? ContactKind.EMAIL : ContactKind.PHONE;
        var result = await accountSettingsService.StartContactChangeAsync(User.GetUserId(), kind, null, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }

    [HttpPost("contact-change/{challengeId:guid}/verify-current")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> VerifyCurrentContactAsync(
        Guid challengeId, VerifyContactChangeRequest request, CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.VerifyCurrentContactAsync(
            User.GetUserId(), challengeId, request.Code, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }

    [HttpPost("contact-change/{challengeId:guid}/confirm")]
    [EnableRateLimiting("auth-sensitive")]
    public async Task<IResult> ConfirmContactChangeAsync(
        Guid challengeId, VerifyContactChangeRequest request, CancellationToken cancellationToken)
    {
        var result = await accountSettingsService.ConfirmContactChangeAsync(
            User.GetUserId(), challengeId, request.Code, cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }
}
