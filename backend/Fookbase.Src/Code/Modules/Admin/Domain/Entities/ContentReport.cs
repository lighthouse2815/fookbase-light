using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Admin.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Entities;

[Index(nameof(Status), nameof(CreatedAtUtc), nameof(Id))]
[Index(nameof(ReporterUserId), nameof(TargetType), nameof(TargetId), IsUnique = true)]
[Index(nameof(TargetType), nameof(TargetId), nameof(Status), nameof(CreatedAtUtc))]
public sealed class ContentReport : Entity
{
    public Guid Id { get; private set; }

    public Guid ReporterUserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Restrict)]
    public User ReporterUser { get; private set; } = null!;

    public ReportTargetType TargetType { get; private set; }

    public Guid TargetId { get; private set; }

    public ReportReason Reason { get; private set; }

    [MaxLength(500)]
    public string? Details { get; private set; }

    public ContentReportStatus Status { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    private ContentReport() { }

    public ContentReport(
        Guid reporterUserId,
        ReportTargetType targetType,
        Guid targetId,
        ReportReason reason,
        string? details,
        DateTimeOffset createdAtUtc)
    {
        Id = Guid.NewGuid();
        ReporterUserId = reporterUserId;
        TargetType = targetType;
        TargetId = targetId;
        Reason = reason;
        Details = details;
        Status = ContentReportStatus.PENDING;
        CreatedAtUtc = createdAtUtc;
    }

    public override object[] GetKeys() => [Id];

    public void UpdateStatus(ContentReportStatus status, DateTimeOffset resolvedAtUtc)
    {
        if (status == ContentReportStatus.PENDING)
        {
            throw new ArgumentException("A report cannot be moved back to pending.");
        }

        Status = status;
        ResolvedAtUtc ??= resolvedAtUtc;
    }
}
