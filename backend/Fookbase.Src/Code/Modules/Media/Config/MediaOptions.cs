namespace Fookbase.Api.Modules.Media.Config;

public sealed class MediaOptions
{
    public const string SectionName = "Media";

    public long MaximumImageSizeBytes { get; init; } = 20L * 1024 * 1024;
    public long MaximumVideoSizeBytes { get; init; } = 500L * 1024 * 1024;
    public int UploadUrlExpiryMinutes { get; init; } = 15;
    public int DownloadUrlExpiryMinutes { get; init; } = 5;
    public int MinimumReelDurationMs { get; init; } = 1_000;
    public int MaximumReelDurationMs { get; init; } = 180_000;
    public int MaximumStoryVideoDurationMs { get; init; } = 60_000;

    public void Validate()
    {
        if (MaximumImageSizeBytes <= 0 || MaximumVideoSizeBytes <= 0 ||
            UploadUrlExpiryMinutes <= 0 || DownloadUrlExpiryMinutes <= 0 ||
            MinimumReelDurationMs <= 0 ||
            MaximumReelDurationMs < MinimumReelDurationMs || MaximumStoryVideoDurationMs <= 0)
        {
            throw new InvalidOperationException("Media size, expiry and duration settings must be positive and consistent.");
        }
    }
}
