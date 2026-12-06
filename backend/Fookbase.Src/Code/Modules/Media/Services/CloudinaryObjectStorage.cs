using Fookbase.Api.Modules.Media.Domain.Enums;
using Fookbase.Api.Modules.Media.Abstractions;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using CloudinaryDotNet;
using CloudinaryDotNet.Actions;
using Fookbase.Api.Modules.Media.Config;

namespace Fookbase.Api.Modules.Media.Services;

internal sealed class CloudinaryObjectStorage(
    Cloudinary cloudinary,
    CloudinaryOptions cloudinaryOptions) : IObjectStorage
{
    internal const string VideoTransformation = "ac_aac,vc_h264";
    internal const string PosterTransformation = "c_limit,so_0,w_720";

    public Task<DirectUploadIntent> CreateDirectUploadIntentAsync(string objectKey, MediaType mediaType,
        TimeSpan expiry, CancellationToken cancellationToken = default)
    {
        var expiresAt = DateTimeOffset.UtcNow.Add(expiry);
        var timestamp = expiresAt.AddHours(-1).ToUnixTimeSeconds().ToString();
        var fields = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["public_id"] = objectKey,
            ["timestamp"] = timestamp,
            ["type"] = "authenticated",
            ["allowed_formats"] = Path.GetExtension(objectKey).TrimStart('.'),
            ["overwrite"] = "false"
        };
        if (mediaType == MediaType.VIDEO)
        {
            fields["eager"] = $"{VideoTransformation}/mp4|{PosterTransformation}/jpg";
            fields["eager_async"] = "true";
            if (!string.IsNullOrWhiteSpace(cloudinaryOptions.VideoWebhookUrl))
            {
                fields["eager_notification_url"] = cloudinaryOptions.VideoWebhookUrl;
            }
        }

        var signature = cloudinary.Api.SignParameters(new SortedDictionary<string, object>(
            fields.ToDictionary(pair => pair.Key, pair => (object)pair.Value), StringComparer.Ordinal));
        fields["api_key"] = cloudinaryOptions.ApiKey;
        fields["signature"] = signature;
        var resourceType = mediaType == MediaType.VIDEO ? "video" : "image";
        return Task.FromResult(new DirectUploadIntent(
            $"https://api.cloudinary.com/v1_1/{cloudinaryOptions.CloudName}/{resourceType}/upload", fields));
    }

    public Task<string> CreateSignedGetUrlAsync(string objectKey, MediaType mediaType,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(
            (mediaType == MediaType.VIDEO ? cloudinary.Api.UrlVideoUp : cloudinary.Api.UrlImgUp)
                .Secure(true).Type("authenticated").Signed(true)
                .Format(Path.GetExtension(objectKey).TrimStart('.'))
                .BuildUrl(objectKey));

    public async Task<StoredObjectInfo?> GetInfoAsync(string objectKey, MediaType mediaType,
        CancellationToken cancellationToken = default)
    {
        var result = await cloudinary.GetResourceAsync(new GetResourceParams(objectKey)
        {
            ResourceType = ToResourceType(mediaType),
            Type = "authenticated",
            ImageMetadata = mediaType == MediaType.VIDEO
        }, cancellationToken);
        if (result.Error is not null) return null;
        var authenticated = string.Equals(result.Type, "authenticated", StringComparison.OrdinalIgnoreCase);
        var video = authenticated && mediaType == MediaType.VIDEO ? GetRenditions(result, objectKey) : null;
        return new StoredObjectInfo(result.Bytes, authenticated, result.Format, video);
    }

    private CloudVideoRenditions? GetRenditions(GetResourceResult result, string objectKey)
    {
        var duration = (double?)result.JsonObj?["duration"] ?? (double?)result.JsonObj?["video"]?["duration"]
            ?? (double?)result.JsonObj?["media_metadata"]?["duration"];
        var variants = result.Derived;
        if (variants is null ||
            !variants.Any(variant => MatchesRendition(variant.Format, variant.Transformation, "mp4", VideoTransformation)) ||
            !variants.Any(variant => MatchesRendition(variant.Format, variant.Transformation, "jpg", PosterTransformation)))
        {
            return null;
        }

        return CreateVideoRenditions(cloudinary, objectKey, result.Version, duration, result.Width, result.Height);
    }

    internal static CloudVideoRenditions? CreateVideoRenditions(Cloudinary cloudinary, string objectKey,
        string? version, double? duration, int? width, int? height)
    {
        if (duration is not (> 0 and < long.MaxValue / 1000d) || width is not > 0 || height is not > 0)
        {
            return null;
        }

        return new CloudVideoRenditions(
            BuildRenditionUrl("mp4", VideoTransformation), BuildRenditionUrl("jpg", PosterTransformation),
            Math.Max(1, checked((long)Math.Round(duration.Value * 1000))), width.Value, height.Value);

        string BuildRenditionUrl(string format, string transformation) => cloudinary.Api.UrlVideoUp.Secure(true)
            .Type("authenticated").Signed(true).Version(version)
            .Transform(new Transformation().RawTransformation(transformation)).Format(format).BuildUrl(objectKey);
    }

    internal static bool MatchesRendition(string? actualFormat, string? actualTransformation,
        string format, string transformation) =>
        actualFormat == format &&
        (actualTransformation == transformation || actualTransformation == $"{transformation}/{format}");

    public async Task DeleteAsync(string objectKey, MediaType mediaType, CancellationToken cancellationToken = default)
    {
        var result = await cloudinary.DestroyAsync(new DeletionParams(objectKey)
        {
            ResourceType = ToResourceType(mediaType), Type = "authenticated", Invalidate = true
        });
        if (result.Error is not null || result.Result is not ("ok" or "not found"))
        {
            throw new InvalidOperationException(result.Error?.Message ?? "Cloudinary did not confirm the deletion.");
        }
    }

    private static ResourceType ToResourceType(MediaType mediaType) =>
        mediaType == MediaType.VIDEO ? ResourceType.Video : ResourceType.Image;
}
