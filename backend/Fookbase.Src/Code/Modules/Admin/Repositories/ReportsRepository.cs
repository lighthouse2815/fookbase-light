using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Posts.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Repositories;

public sealed class ReportsRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, ContentReport>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<bool> UserExistsAsync(Guid reportedUserId, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().AnyAsync(
                user => user.Id == reportedUserId,
                cancellationToken);

    internal Task<Post?> FindPostAsync(Guid postId, CancellationToken cancellationToken) =>
        dbContext.Posts.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == postId && item.DeletedAtUtc == null,
            cancellationToken);

    internal Task<Group?> FindGroupAsync(Guid groupId, CancellationToken cancellationToken) =>
        dbContext.Groups.AsNoTracking().SingleOrDefaultAsync(
            group => group.Id == groupId && group.DeletedAtUtc == null, cancellationToken);

    internal Task<int> CountPublishedPostsAsync(CancellationToken cancellationToken) =>
        dbContext.Posts.CountAsync(post => post.DeletedAtUtc == null, cancellationToken);

    internal Task<int> CountPendingReportsAsync(CancellationToken cancellationToken) =>
        dbContext.ContentReports.CountAsync(
            report => report.Status == ContentReportStatus.PENDING,
            cancellationToken);

    internal Task<ContentReport?> FindReportForUpdateAsync(Guid reportId, CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Id == reportId, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<bool> HasAlreadyReportedAsync(
        Guid reporterUserId,
        ReportTargetType targetType,
        Guid targetId,
        CancellationToken cancellationToken) =>
        dbContext.ContentReports.AnyAsync(
            report => report.ReporterUserId == reporterUserId &&
                      report.TargetType == targetType && report.TargetId == targetId,
            cancellationToken);

    internal IQueryable<ContentReport> QueryContentReports() =>
        dbContext.ContentReports.AsNoTracking();

}
