using Fookbase.Api.Shared.ErrorHandling;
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
    GoogleAuthenticationOptions googleAuthenticationOptions,
    GoogleMobileOptions googleMobileOptions,
    IGoogleExternalIdentityReader googleExternalIdentityReader,
    GoogleAuthenticationService googleAuthenticationService) : ControllerBase
{
    [HttpGet("providers")]
    [AllowAnonymous]
    public IResult GetExternalProviders(string? client = null) =>
        Results.Ok(new ExternalAuthenticationProvidersResponse(
            googleAuthenticationOptions.Enabled,
            client is null ? googleMobileOptions.HasEnabledClient : googleMobileOptions.IsClientEnabled(client)));

    [HttpGet("google/start")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public IResult StartGoogle(
        string? client)
    {
        var supportedClient = googleAuthenticationService.RequireSupportedWebClient(client);

        return Results.Challenge(
            new AuthenticationProperties
            {
                RedirectUri = $"/api/auth/google/callback?client={Uri.EscapeDataString(supportedClient)}"
            },
            [IdentityModuleConstants.ExternalLogin.GoogleScheme]);
    }

    [HttpGet("google/callback")]
    [AllowAnonymous]
    public async Task<IResult> CompleteGoogleCallbackAsync(
        string? client,
        CancellationToken cancellationToken)
    {
        var supportedClient = googleAuthenticationService.RequireSupportedWebClient(client);

        var identity = await googleExternalIdentityReader.ReadAsync(
            HttpContext,
            cancellationToken) ?? throw new BusinessException(ErrorCode.INVALID_GOOGLE_IDENTITY);

        if (identity.Properties?.GetString(IdentityModuleConstants.ExternalLogin.ClientItem) is not null)
        {
            // Native OAuth state must only be redeemed through its PKCE-bound callback.
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_CLIENT);
        }

        var completion = await googleAuthenticationService.CreateCompletionAsync(
            supportedClient,
            identity.ProviderKey,
            identity.Email,
            identity.EmailVerified,
            cancellationToken);

        var target = googleAuthenticationOptions.GetClientLoginUri(supportedClient);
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
        var result = await googleAuthenticationService.ExchangeAsync(
            request,
            Request.Headers.UserAgent.ToString(),
            cancellationToken);

        return Results.Ok(AuthenticationCookie.Present(HttpContext, result));
    }

    [HttpPost("google/link")]
    [AllowAnonymous]
    [EnableRateLimiting("auth-login")]
    public async Task<IResult> LinkGoogleAsync(
        GoogleLinkRequest request,
        CancellationToken cancellationToken)
    {
        var result = await googleAuthenticationService.LinkExistingAsync(
            request,
            Request.Headers.UserAgent.ToString(),
            cancellationToken);

        return Results.Ok(AuthenticationCookie.Present(HttpContext, result));
    }

}
