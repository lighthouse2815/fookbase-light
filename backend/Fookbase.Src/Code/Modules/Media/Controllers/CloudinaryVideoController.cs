using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CloudinaryDotNet;
using Fookbase.Api.Modules.Media.Config;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Media.Controllers;

[ApiController]
[Route("api/media/cloudinary/video")]
[AllowAnonymous]
public sealed class CloudinaryVideoController(
    CloudinaryOptions options, Cloudinary cloudinary, MediaService service, TimeProvider timeProvider)
    : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(64 * 1024)]
    public async Task<IActionResult> NotifyAsync(CancellationToken cancellationToken)
    {
        var signature = Request.Headers["X-Cld-Signature"].ToString();
        var timestamp = Request.Headers["X-Cld-Timestamp"].ToString();
        var now = timeProvider.GetUtcNow().ToUnixTimeSeconds();
        if (!long.TryParse(timestamp, NumberStyles.None, CultureInfo.InvariantCulture, out var sentAt) ||
            sentAt < now - 3600 || sentAt > now + 60 || signature.Length is not (40 or 64))
        {
            return Unauthorized();
        }

        using var reader = new StreamReader(Request.Body, Encoding.UTF8);
        var body = await reader.ReadToEndAsync(cancellationToken);
        var secret = string.IsNullOrWhiteSpace(options.VideoWebhookSecret) ? options.ApiSecret : options.VideoWebhookSecret;
        var payload = Encoding.UTF8.GetBytes(body + timestamp + secret);
        var expected = signature.Length == 40 ? SHA1.HashData(payload) : SHA256.HashData(payload);
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(signature), Encoding.ASCII.GetBytes(Convert.ToHexStringLower(expected))))
        {
            return Unauthorized();
        }

        VideoNotification? notification;
        try
        {
            notification = JsonSerializer.Deserialize<VideoNotification>(body);
        }
        catch (JsonException)
        {
            return BadRequest();
        }

        if (notification is not { NotificationType: "eager", PublicId: { } objectKey } ||
            !Guid.TryParseExact(Path.GetFileNameWithoutExtension(objectKey), "N", out var mediaId))
        {
            return Ok();
        }

        var failed = notification.Status == "failed" || notification.State == "failed" ||
            notification.Eager?.Any(item => item?.Status == "failed" || item?.State == "failed") == true;
        var video = failed ? null : ReadVideoRenditions(notification, objectKey);
        return await service.AcceptCloudVideoNotificationAsync(mediaId, objectKey, video, failed, cancellationToken)
            ? Ok()
            : StatusCode(StatusCodes.Status503ServiceUnavailable);
    }

    private CloudVideoRenditions? ReadVideoRenditions(VideoNotification notification, string objectKey)
    {
        var video = notification.Eager?.FirstOrDefault(item =>
            item is { SecureUrl.Length: > 0 } &&
            CloudinaryObjectStorage.MatchesRendition(
                item.Format, item.Transformation, "mp4", CloudinaryObjectStorage.VideoTransformation));
        var poster = notification.Eager?.FirstOrDefault(item =>
            item is { SecureUrl.Length: > 0 } &&
            CloudinaryObjectStorage.MatchesRendition(
                item.Format, item.Transformation, "jpg", CloudinaryObjectStorage.PosterTransformation));
        if (video is null || poster is null)
        {
            return null;
        }

        var version = ReadDeliveryVersion(video.SecureUrl, objectKey, "mp4");
        if (version is null || version != ReadDeliveryVersion(poster.SecureUrl, objectKey, "jpg"))
        {
            return null;
        }

        return CloudinaryObjectStorage.CreateVideoRenditions(
            cloudinary, objectKey, version.Value.ToString(CultureInfo.InvariantCulture),
            notification.Duration ?? video.Duration, notification.Width ?? video.Width, notification.Height ?? video.Height);
    }

    private long? ReadDeliveryVersion(string? secureUrl, string objectKey, string format)
    {
        var assetSuffix = $"/{objectKey}.{format}";
        if (!Uri.TryCreate(secureUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps || uri.Host != "res.cloudinary.com" ||
            !uri.AbsolutePath.StartsWith($"/{options.CloudName}/video/authenticated/", StringComparison.Ordinal) ||
            !uri.AbsolutePath.EndsWith(assetSuffix, StringComparison.Ordinal))
        {
            return null;
        }

        var prefix = uri.AbsolutePath.AsSpan(0, uri.AbsolutePath.Length - assetSuffix.Length);
        var version = prefix[(prefix.LastIndexOf('/') + 1)..];
        return version.Length > 1 && version[0] == 'v' &&
            long.TryParse(version[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var number) && number > 0
            ? number
            : null;
    }

    private sealed record VideoNotification(
        [property: JsonPropertyName("notification_type")] string? NotificationType,
        [property: JsonPropertyName("public_id")] string? PublicId,
        [property: JsonPropertyName("duration")] double? Duration,
        [property: JsonPropertyName("width")] int? Width,
        [property: JsonPropertyName("height")] int? Height,
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("state")] string? State,
        [property: JsonPropertyName("eager")] Rendition?[]? Eager);

    private sealed record Rendition(
        [property: JsonPropertyName("format")] string? Format,
        [property: JsonPropertyName("transformation")] string? Transformation,
        [property: JsonPropertyName("secure_url")] string? SecureUrl,
        [property: JsonPropertyName("duration")] double? Duration,
        [property: JsonPropertyName("width")] int? Width,
        [property: JsonPropertyName("height")] int? Height,
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("state")] string? State);
}
