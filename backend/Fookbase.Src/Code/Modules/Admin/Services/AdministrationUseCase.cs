using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Admin.DTOs.Requests;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class AdministrationUseCase(
    AdministrationService administrationService,
    ReportsService reportsService,
    ModerationService moderationService,
    PostsService postsService,
    HashtagsService hashtagsService,
    AdminRepository adminRepository)
{
    public async Task<object> GetReportsAsync(AdminReportPageRequest request, CancellationToken cancellationToken) =>
        !string.IsNullOrWhiteSpace(request.Cursor) || !string.IsNullOrWhiteSpace(request.TargetType)
            ? await moderationService.GetQueueAsync(request, cancellationToken)
            : await reportsService.GetReportsAsync(request, cancellationToken);

    public async Task<AdminDashboardResponse> GetDashboardAsync(
        CancellationToken cancellationToken = default)
    {
        var totalUsers = await administrationService.CountUsersAsync(cancellationToken);
        var activeUsers = await administrationService.CountActiveUsersAsync(cancellationToken);
        var moderation = await reportsService.GetModerationSummaryAsync(cancellationToken);
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var start = today.AddDays(-29);
        var activity = await adminRepository.LoadDailyStatsAsync(start, today.AddDays(1), cancellationToken);
        var reportsByStatus = await adminRepository.LoadReportsByStatusAsync(cancellationToken);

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

    public Task<IReadOnlyList<HashtagCountResponse>> GetTopHashtagsAsync(int days, CancellationToken cancellationToken)
    {
        if (days is not (7 or 30))
        {
            throw new BusinessException(ErrorCode.VALIDATION_FAILED,
                new Dictionary<string, string[]> { ["days"] = ["Chọn khoảng thời gian 7 hoặc 30 ngày."] });
        }

        return hashtagsService.GetTopPublicHashtagsAsync(days, cancellationToken);
    }

    public async Task DeletePostAsync(
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        var result = await postsService.DeletePostForModerationAsync(postId, cancellationToken);
        if (!result.Succeeded) throw new BusinessException(result.Error!);
    }
}
