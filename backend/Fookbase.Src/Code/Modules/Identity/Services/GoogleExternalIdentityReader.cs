using System.Security.Claims;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authentication;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed record GoogleExternalIdentity(string ProviderKey, string Email, bool EmailVerified,
    AuthenticationProperties? Properties);

public interface IGoogleExternalIdentityReader
{
    Task<GoogleExternalIdentity?> ReadAsync(
        HttpContext context,
        CancellationToken cancellationToken = default);
}

public sealed class GoogleExternalIdentityReader(IAuthenticationService authenticationService)
    : IGoogleExternalIdentityReader
{
    public async Task<GoogleExternalIdentity?> ReadAsync(
        HttpContext context,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var authentication = await authenticationService.AuthenticateAsync(context, IdentityModuleConstants.ExternalLogin.ExternalScheme);
        await authenticationService.SignOutAsync(context, IdentityModuleConstants.ExternalLogin.ExternalScheme, null);
        if (!authentication.Succeeded || authentication.Principal is null)
        {
            return null;
        }

        var providerKey = authentication.Principal.FindFirstValue("sub");
        var email = authentication.Principal.FindFirstValue("email");
        var verifiedValue = authentication.Principal.FindFirstValue("email_verified");
        if (string.IsNullOrWhiteSpace(providerKey) || string.IsNullOrWhiteSpace(email) ||
            !bool.TryParse(verifiedValue, out var emailVerified))
        {
            return null;
        }

        return new GoogleExternalIdentity(providerKey, email, emailVerified, authentication.Properties);
    }
}
