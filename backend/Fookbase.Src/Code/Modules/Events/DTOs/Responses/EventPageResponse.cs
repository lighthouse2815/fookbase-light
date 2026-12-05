namespace Fookbase.Api.Modules.Events.DTOs.Responses;

public sealed record EventPageResponse<T>(
    IReadOnlyList<T> Items,
    int Offset,
    int Limit,
    int Total);
