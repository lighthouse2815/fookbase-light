namespace Fookbase.Api.Modules.Media.DTOs.Responses;

public sealed record StoredObjectInfo(
    long SizeBytes,
    bool IsAuthenticated,
    string? Format,
    CloudVideoRenditions? Video = null);
