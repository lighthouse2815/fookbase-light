using Fookbase.Api.Shared.ErrorHandling;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Config;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Services;
using Fookbase.Api.Modules.Mobile.Config;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using AuthenticationProperties = Microsoft.AspNetCore.Authentication.AuthenticationProperties;

namespace Fookbase.Api.Modules.Identity.Controllers;

[ApiController]
[Route("api/auth")]
public sealed class GoogleController(
    GoogleAuthenticationOptions googleOptions,
    GoogleMobileOptions mobileOptions,
    IGoogleExternalIdentityReader identityReader,
    GoogleAuthenticationService googleAuthentication) : ControllerBase
{
    [HttpGet("providers")]
    [AllowAnonymous]
    public IResult GetExternalProviders(string? client = null) =>
        Results.Ok(ApiResponse.Success(new ExternalAuthenticationProvidersResponse(googleOptions.Enabled,
            client is null ? mobileOptions.HasEnabledClient : mobileOptions.IsClientEnabled(client)), HttpContext));

    [HttpGet("google/start")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public IResult StartGoogle(
        string? client)
    {
        if (!googleOptions.Enabled)
        {
            throw new BusinessException(ErrorCode.GOOGLE_UNAVAILABLE);
        }

        if (!IsSupportedGoogleClient(client))
        {
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_CLIENT);
        }

        return Results.Challenge(
            new AuthenticationProperties
            {
                RedirectUri = $"/api/auth/google/callback?client={Uri.EscapeDataString(client!)}"
            },
            [IdentityModuleConstants.ExternalLogin.GoogleScheme]);
    }

    [HttpGet("google/callback")]
    [AllowAnonymous]
    public async Task<IResult> CompleteGoogleCallbackAsync(
        string? client,
        CancellationToken cancellationToken)
    {
        if (!googleOptions.Enabled)
        {
            throw new BusinessException(ErrorCode.GOOGLE_UNAVAILABLE);
        }

        if (!IsSupportedGoogleClient(client))
        {
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_CLIENT);
        }

        var identity = await identityReader.ReadAsync(HttpContext, cancellationToken) ?? throw new BusinessException(ErrorCode.INVALID_GOOGLE_IDENTITY);
        if (identity.Properties?.GetString(IdentityModuleConstants.ExternalLogin.ClientItem) is not null)
        {
            // Native OAuth state must only be redeemed through its PKCE-bound callback.
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_CLIENT);
        }

        var completion = await googleAuthentication.CreateCompletionAsync(
            client!,
            identity.ProviderKey,
            identity.Email,
            identity.EmailVerified,
            cancellationToken);

        var target = googleOptions.GetClientLoginUri(client!);
        var query = new Dictionary<string, string?>
        {
            ["provider"] = "google",
            ["code"] = completion.Code,
            ["mode"] = completion.Mode,
            ["email"] = completion.Email
        };
        return Results.Redirect(QueryHelpers.AddQueryString(target, query));
    }

    [HttpPost("google/exchange")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IResult> ExchangeGoogleCompletionAsync(
        GoogleCompletionRequest request,
        CancellationToken cancellationToken)
    {
        if (!googleOptions.Enabled)
        {
            throw new BusinessException(ErrorCode.GOOGLE_UNAVAILABLE);
        }

        if (!IsSupportedGoogleClient(request.Client))
        {
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_CLIENT);
        }

        var result = await googleAuthentication.ExchangeAsync(
            request.Code ?? string.Empty,
            request.Client!,
            request.DateOfBirth,
            request.Gender,
            Request.Headers.UserAgent.ToString(),
            cancellationToken);
        return Results.Ok(ApiResponse.Success(AuthenticationCookie.Present(HttpContext, result), HttpContext));
    }

    [HttpPost("google/link")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IResult> LinkGoogleAsync(
        GoogleLinkRequest request,
        CancellationToken cancellationToken)
    {
        if (!googleOptions.Enabled)
        {
            throw new BusinessException(ErrorCode.GOOGLE_UNAVAILABLE);
        }

        if (!IsSupportedGoogleClient(request.Client))
        {
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_CLIENT);
        }

        var result = await googleAuthentication.LinkExistingAsync(
            request.Code ?? string.Empty,
            request.Client!,
            request.Password ?? string.Empty,
            Request.Headers.UserAgent.ToString(),
            cancellationToken);
        return Results.Ok(ApiResponse.Success(AuthenticationCookie.Present(HttpContext, result), HttpContext));
    }

    private static bool IsSupportedGoogleClient(string? client) => client is
        IdentityModuleConstants.ExternalLogin.Clients.Web or IdentityModuleConstants.ExternalLogin.Clients.ZolaLight;
}
