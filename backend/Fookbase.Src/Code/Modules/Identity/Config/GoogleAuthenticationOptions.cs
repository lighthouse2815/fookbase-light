using Fookbase.Api.Modules.Identity.Common;

namespace Fookbase.Api.Modules.Identity.Config;

public sealed class GoogleAuthenticationOptions
{
    public bool Enabled { get; init; }

    public string ClientId { get; init; } = string.Empty;

    public string ClientSecret { get; init; } = string.Empty;

    public string WebBaseUrl { get; init; } = string.Empty;

    public string ZolaLightBaseUrl { get; init; } = string.Empty;

    public void Validate(bool production)
    {
        if (!Enabled)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ClientId))
        {
            throw new InvalidOperationException("GoogleAuthentication:ClientId is required when Google authentication is enabled.");
        }

        if (string.IsNullOrWhiteSpace(ClientSecret))
        {
            throw new InvalidOperationException("GoogleAuthentication:ClientSecret is required when Google authentication is enabled.");
        }

        ValidateClientUrl(WebBaseUrl, "GoogleAuthentication:WebBaseUrl", production);
        ValidateClientUrl(ZolaLightBaseUrl, "GoogleAuthentication:ZolaLightBaseUrl", production);
    }

    public string GetClientLoginUri(string client) => client switch
    {
        IdentityModuleConstants.ExternalLogin.Clients.Web => BuildLoginUri(WebBaseUrl, "GoogleAuthentication:WebBaseUrl"),
        IdentityModuleConstants.ExternalLogin.Clients.ZolaLight => BuildLoginUri(ZolaLightBaseUrl, "GoogleAuthentication:ZolaLightBaseUrl"),
        _ => throw new InvalidOperationException("The Google authentication client is unsupported.")
    };

    private static void ValidateClientUrl(string value, string name, bool production)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
        {
            throw new InvalidOperationException($"{name} must be an absolute URL when Google authentication is enabled.");
        }

        if (production && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException($"{name} must use HTTPS in Production.");
        }
    }

    private static string BuildLoginUri(string value, string name)
    {
        ValidateClientUrl(value, name, production: false);
        return $"{value.TrimEnd('/')}/login";
    }
}
