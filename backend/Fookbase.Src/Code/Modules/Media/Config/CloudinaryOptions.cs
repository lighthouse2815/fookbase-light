namespace Fookbase.Api.Modules.Media.Config;

public sealed class CloudinaryOptions
{
    public const string SectionName = "Cloudinary";

    public string CloudName { get; init; } = string.Empty;
    public string ApiKey { get; init; } = string.Empty;
    public string ApiSecret { get; init; } = string.Empty;
    public string? VideoWebhookUrl { get; init; }
    public string? VideoWebhookSecret { get; init; }

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(CloudName) || string.IsNullOrWhiteSpace(ApiKey) ||
            string.IsNullOrWhiteSpace(ApiSecret))
        {
            throw new InvalidOperationException("Cloudinary cloud name, API key and API secret are required.");
        }

        if (!string.IsNullOrWhiteSpace(VideoWebhookUrl) &&
            (!Uri.TryCreate(VideoWebhookUrl, UriKind.Absolute, out var webhook) || webhook.Scheme != Uri.UriSchemeHttps))
        {
            throw new InvalidOperationException("Cloudinary video webhook URL must use HTTPS.");
        }
    }
}
