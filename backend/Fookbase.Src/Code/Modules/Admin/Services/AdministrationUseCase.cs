using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Posts.Services;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class AdministrationUseCase(
    AdministrationService administrationService,
    ReportsService reportsService,
    PostsService postsService,
    AdminRepository repository)
{
    public async Task<AdminDashboardResponse> GetDashboardAsync(
        CancellationToken cancellationToken = default)
    {
        var totalUsers = await administrationService.CountUsersAsync(cancellationToken);
        var activeUsers = await administrationService.CountActiveUsersAsync(cancellationToken);
        var moderation = await reportsService.GetModerationSummaryAsync(cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = today.AddDays(-29);
        var activity = await repository.LoadDailyStatsAsync(start, today.AddDays(1), cancellationToken);
        var reportsByStatus = await repository.LoadReportsByStatusAsync(cancellationToken);

        return new AdminDashboardResponse(
            totalUsers,
            activeUsers,
            moderation.ActivePostCount,
            moderation.PendingReportCount)
        {
            Activity = Enumerable.Range(0, 30).Select(offset =>
            {
                var date = start.AddDays(offset);
                var day = activity.GetValueOrDefault(date);
                return new AdminDailyActivity(date, day?.NewUsers ?? 0, day?.VisiblePosts ?? 0, day?.NewReports ?? 0);
            }).ToArray(),
            ReportStatuses = Enum.GetValues<ContentReportStatus>()
                .Select(status => new AdminReportStatusCount(status.ToString().ToLowerInvariant(),
                    reportsByStatus.GetValueOrDefault(status))).ToArray()
        };
    }

    public Task<ApplicationResult> DeletePostAsync(
        Guid postId,
        CancellationToken cancellationToken = default) =>
        postsService.DeletePostForModerationAsync(postId, cancellationToken);
}
