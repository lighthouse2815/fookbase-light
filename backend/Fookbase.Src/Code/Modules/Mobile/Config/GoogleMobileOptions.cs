namespace Fookbase.Api.Modules.Mobile.Config;

public sealed class GoogleMobileOptions
{
    internal const string DefaultClient = "mobile";
    private const string ZolaClient = "zola-mobile";

    public bool Enabled { get; init; }

    public string MobileCallbackUrl { get; init; } = string.Empty;

    public string ZolaMobileCallbackUrl { get; init; } = string.Empty;

    internal bool HasEnabledClient => IsClientEnabled(DefaultClient) || IsClientEnabled(ZolaClient);

    internal bool IsClientEnabled(string client) => GetCallbackUrl(client) is not null;

    internal string? GetCallbackUrl(string? client) => Enabled ? client switch
    {
        DefaultClient when !string.IsNullOrWhiteSpace(MobileCallbackUrl) => MobileCallbackUrl,
        ZolaClient when !string.IsNullOrWhiteSpace(ZolaMobileCallbackUrl) => ZolaMobileCallbackUrl,
        _ => null
    } : null;

    public void Validate()
    {
        if (!Enabled) return;

        ValidateCallbackUrl(MobileCallbackUrl, "GoogleAuthentication:MobileCallbackUrl");
        ValidateCallbackUrl(ZolaMobileCallbackUrl, "GoogleAuthentication:ZolaMobileCallbackUrl");
    }

    private static void ValidateCallbackUrl(string value, string name)
    {
        if (!string.IsNullOrWhiteSpace(value) &&
            (!Uri.TryCreate(value, UriKind.Absolute, out var callback) ||
             callback.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(callback.Host) ||
             !string.IsNullOrEmpty(callback.UserInfo) || !string.IsNullOrEmpty(callback.Query) || !string.IsNullOrEmpty(callback.Fragment)))
        {
            throw new InvalidOperationException($"{name} must be an explicit HTTPS callback without query, fragment or credentials.");
        }
    }
}
