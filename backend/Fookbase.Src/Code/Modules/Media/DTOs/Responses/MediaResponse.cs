namespace Fookbase.Api.Modules.Media.DTOs.Responses;

public sealed record MediaResponse(
    Guid Id,
    Guid OwnerUserId,
    string MediaType,
    string Status,
    string ContentType,
    long SizeBytes,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DeletedAtUtc,
    long? DurationMs,
    int? Width,
    int? Height,
    bool HasProcessedVideo);
