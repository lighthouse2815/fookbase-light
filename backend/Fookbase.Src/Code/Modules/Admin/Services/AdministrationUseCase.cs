using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class AdministrationUseCase(
    AdministrationService administrationService,
    ReportsService reportsService,
    PostsService postsService,
    AdminRepository repository,
    FookbaseUnitOfWork unitOfWork)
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

    public async Task<ApplicationResult> DeletePostAsync(
        Guid postId,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            var result = await postsService.DeletePostForModerationAsync(postId, cancellationToken);
            if (!result.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return result;
            }

            await transaction.CommitAsync(cancellationToken);
            return ApplicationResult.Success();
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
