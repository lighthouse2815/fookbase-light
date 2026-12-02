using Fookbase.Api.Modules.AdminAudit.DTOs.Requests;
using Fookbase.Api.Modules.AdminAudit.DTOs.Responses;
using Fookbase.Api.Modules.AdminAudit.Entities;
using Fookbase.Api.Modules.AdminAudit.Repositories;
using Fookbase.Api.Shared.Common;

namespace Fookbase.Api.Modules.AdminAudit.Services;

public sealed class AdminAuditService(AdminAuditRepository repository, FookbaseUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task<AdminAuditPageResponse> ListAsync(
        AdminAuditPageRequest request, CancellationToken cancellationToken)
    {
        var cursor = TimestampCursor.DecodeOrNull(request.Cursor);
        var entries = await repository.ListAsync(
            request.Query, request.Outcome, cursor, request.Limit + 1, cancellationToken);
        var items = entries.Take(request.Limit).Select(entry => new AdminAuditEntryResponse(
            entry.Id, entry.ActorUserId, entry.ActorUsername, entry.Operation, entry.Method, entry.Route,
            entry.TargetType, entry.TargetId, entry.StatusCode, entry.RequestId, entry.CreatedAtUtc)).ToArray();

        var nextCursor = entries.Count > request.Limit
            ? new TimestampCursor(items[^1].CreatedAtUtc, items[^1].Id).Encode()
            : null;
        return new AdminAuditPageResponse(items, nextCursor);
    }

    internal async Task<Guid> BeginAsync(
        Guid actorId, string? actorUsername, string operation, string method, string route,
        string targetType, Guid? targetId, string requestId, CancellationToken cancellationToken)
    {
        var entry = new AdminAuditEntry(Guid.NewGuid(), actorId, actorUsername, operation, method, route,
            targetType, targetId, requestId, timeProvider.GetUtcNow());
        await repository.InsertAsync(entry, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return entry.Id;
    }

    internal Task CompleteAsync(Guid id, int statusCode) => repository.SetStatusAsync(id, statusCode);
}
