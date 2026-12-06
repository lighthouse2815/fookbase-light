using Fookbase.Api.Shared.ErrorHandling;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Services;
using Fookbase.Api.Modules.Mobile.Config;
using Fookbase.Api.Modules.Mobile.DTOs.Requests;
using Fookbase.Api.Modules.Mobile.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;

namespace Fookbase.Api.Modules.Mobile.Controllers;

[ApiController]
[Route("api/auth/google/mobile")]
public sealed class GoogleMobileController(
    GoogleMobileOptions options,
    IGoogleExternalIdentityReader reader,
    GoogleAuthenticationService service,
    GoogleMobileFlow flow) : ControllerBase
{
    private const string ChallengeItem = "fookbase.code_challenge";
    private const string StateItem = "fookbase.state";

    [HttpGet("start")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public IResult Start(
        string? challenge,
        string? state,
        string? client = null)
    {
        var mobileClient = client ?? GoogleMobileOptions.DefaultClient;
        if (!options.IsClientEnabled(mobileClient))
        {
            return Results.NotFound();
        }
        if (!GoogleMobileFlow.IsValidChallenge(challenge) || !GoogleMobileFlow.IsValidState(state))
        {
            throw new BusinessException(ErrorCode.INVALID_MOBILE_GOOGLE_LOGIN);
        }
        var properties = new AuthenticationProperties { RedirectUri = "/api/auth/google/mobile/callback" };
        properties.Items[IdentityModuleConstants.ExternalLogin.ClientItem] = mobileClient;
        properties.Items[ChallengeItem] = challenge;
        properties.Items[StateItem] = state;
        return Results.Challenge(properties, [IdentityModuleConstants.ExternalLogin.GoogleScheme]);
    }

    [HttpGet("callback")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IResult> CallbackAsync(
        CancellationToken cancellationToken)
    {
        if (!options.HasEnabledClient)
        {
            return Results.NotFound();
        }

        var identity = await reader.ReadAsync(HttpContext, cancellationToken) ?? throw new BusinessException(ErrorCode.INVALID_MOBILE_GOOGLE_LOGIN);
        var client = identity.Properties?.GetString(IdentityModuleConstants.ExternalLogin.ClientItem);
        var callbackUrl = options.GetCallbackUrl(client);
        if (client is null || callbackUrl is null)
        {
            return Results.NotFound();
        }
        var challenge = identity.Properties?.GetString(ChallengeItem);
        var state = identity.Properties?.GetString(StateItem);
        if (!GoogleMobileFlow.IsValidChallenge(challenge) || !GoogleMobileFlow.IsValidState(state))
        {
            throw new BusinessException(ErrorCode.INVALID_MOBILE_GOOGLE_LOGIN);
        }

        var completion = await service.CreateCompletionAsync(
            client,
            identity.ProviderKey,
            identity.Email,
            identity.EmailVerified,
            cancellationToken);
        return Results.Redirect(QueryHelpers.AddQueryString(callbackUrl, new Dictionary<string, string?>
        {
            ["code"] = flow.Protect(completion.Code, challenge!),
            ["state"] = state,
            ["mode"] = completion.Mode ?? "login"
        }));
    }

    [HttpPost("exchange")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IResult> ExchangeAsync(
        GoogleMobileCompletionRequest request,
        CancellationToken cancellationToken)
    {
        var mobileClient = request.Client ?? GoogleMobileOptions.DefaultClient;
        if (!options.IsClientEnabled(mobileClient))
        {
            return Results.NotFound();
        }
        var code = flow.Unprotect(request.Code, request.Verifier);
        if (code is null)
        {
            throw new BusinessException(ErrorCode.INVALID_MOBILE_GOOGLE_LOGIN);
        }
        var result = await service.ExchangeAsync(
            code,
            mobileClient,
            request.DateOfBirth,
            request.Gender,
            Request.Headers.UserAgent.ToString(),
            cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }

    [HttpPost("link")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IResult> LinkAsync(
        GoogleMobileCompletionRequest request,
        CancellationToken cancellationToken)
    {
        var mobileClient = request.Client ?? GoogleMobileOptions.DefaultClient;
        if (!options.IsClientEnabled(mobileClient))
        {
            return Results.NotFound();
        }
        var code = flow.Unprotect(request.Code, request.Verifier);
        if (code is null)
        {
            throw new BusinessException(ErrorCode.INVALID_MOBILE_GOOGLE_LOGIN);
        }
        var result = await service.LinkExistingAsync(
            code,
            mobileClient,
            request.Password ?? string.Empty,
            Request.Headers.UserAgent.ToString(),
            cancellationToken);
        return Results.Ok(ApiResponse.Success(result, HttpContext));
    }
}
