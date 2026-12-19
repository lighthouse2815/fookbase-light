using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Media.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Media.Entities;

[Index(nameof(ObjectKey), IsUnique = true)]
[Index(nameof(OwnerUserId), nameof(CreatedAtUtc))]
public sealed class MediaAsset : Entity
{
    [Key]
    public Guid Id { get; private set; }

    public Guid OwnerUserId { get; private set; }

    public MediaType MediaType { get; private set; }

    [MaxLength(256)]
    public string ObjectKey { get; private set; } = string.Empty;

    [MaxLength(100)]
    public string ContentType { get; private set; } = string.Empty;

    public long SizeBytes { get; private set; }

    public string Url { get; private set; } = null!;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? DeletedAtUtc { get; private set; }

    public long? DurationMs { get; private set; }

    public int? Width { get; private set; }

    public int? Height { get; private set; }

    public string? PosterUrl { get; private set; }

    public bool ProcessingFailed { get; private set; }

    public float[]? ImageEmbedding { get; private set; }

    [MaxLength(200)]
    public string? ImageEmbeddingModel { get; private set; }

    public DateTimeOffset? ImageEmbeddingRetryAtUtc { get; private set; }

    internal bool IsReady => DeletedAtUtc is null && (MediaType == MediaType.IMAGE || DurationMs is not null);

    internal bool IsProcessingVideo => MediaType == MediaType.VIDEO && DeletedAtUtc is null &&
        DurationMs is null && !ProcessingFailed;

    private MediaAsset()
    {
    }

    internal MediaAsset(Guid id, Guid ownerUserId, MediaType mediaType, string objectKey,
        string contentType, long sizeBytes, DateTimeOffset createdAtUtc, string url)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sizeBytes);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        Id = id;
        OwnerUserId = ownerUserId;
        MediaType = mediaType;
        ObjectKey = objectKey;
        ContentType = contentType;
        CreatedAtUtc = createdAtUtc;
        SizeBytes = sizeBytes;
        Url = url;
    }

    public override object[] GetKeys() => [Id];

    internal void CompleteVideo(string url, string posterUrl, long durationMs, int width, int height)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        if (durationMs <= 0 || width <= 0 || height <= 0)
        {
            throw new InvalidOperationException("Video metadata is invalid.");
        }

        PosterUrl = posterUrl;
        DurationMs = durationMs;
        Width = width;
        Height = height;
        Url = url;
    }

    internal void MarkProcessingFailed() => ProcessingFailed = true;

    internal void MarkDeleted(DateTimeOffset deletedAtUtc) => DeletedAtUtc = deletedAtUtc;
}
