using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.AdminAudit.Entities;

[Index(nameof(CreatedAtUtc), nameof(Id), AllDescending = true)]
[Index(nameof(ActorUserId), nameof(CreatedAtUtc), nameof(Id))]
public sealed class AdminAuditEntry : Entity<Guid>
{
    public Guid ActorUserId { get; private set; }

    [MaxLength(256)]
    public string? ActorUsername { get; private set; }

    [MaxLength(120)]
    public string Operation { get; private set; } = null!;

    [MaxLength(8)]
    public string Method { get; private set; } = null!;

    [MaxLength(240)]
    public string Route { get; private set; } = null!;

    [MaxLength(32)]
    public string TargetType { get; private set; } = null!;

    public Guid? TargetId { get; private set; }

    public int? StatusCode { get; private set; }

    [MaxLength(128)]
    public string RequestId { get; private set; } = null!;

    public DateTimeOffset CreatedAtUtc { get; private set; }

    private AdminAuditEntry()
    {
    }

    public AdminAuditEntry(
        Guid id, Guid actorUserId, string? actorUsername, string operation, string method,
        string route, string targetType, Guid? targetId, string requestId, DateTimeOffset createdAtUtc)
        : base(id)
    {
        ActorUserId = actorUserId;
        ActorUsername = actorUsername;
        Operation = operation;
        Method = method;
        Route = route;
        TargetType = targetType;
        TargetId = targetId;
        RequestId = requestId;
        CreatedAtUtc = createdAtUtc;
    }
}
