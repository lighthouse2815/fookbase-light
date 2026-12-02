namespace Fookbase.Api.Modules.AdminAudit.DTOs.Responses;

public sealed record AdminAuditEntryResponse(
    Guid Id, Guid ActorUserId, string? ActorUsername, string Operation, string Method,
    string Route, string TargetType, Guid? TargetId, int? StatusCode, string RequestId, DateTimeOffset CreatedAtUtc);

public sealed record AdminAuditPageResponse(IReadOnlyList<AdminAuditEntryResponse> Items, string? NextCursor);
