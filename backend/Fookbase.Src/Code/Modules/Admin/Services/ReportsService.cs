using Fookbase.Api.Modules.Admin.Mappers;
using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Groups.Services;
using Fookbase.Api.Modules.Pages.Services;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Admin.DTOs.Requests;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Posts.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class ReportsService(
    ReportsRepository reportsRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    UserBlockService userBlockService,
    GroupPostAccessService groupPostAccessService,
    PagePostAccessService pagePostAccessService)
{
    public async Task<ContentReportResponse> ReportUserAsync(
        Guid reporterUserId,
        Guid reportedUserId,
        CreateReportRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await reportsRepository.UserExistsAsync(reportedUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.REPORT_TARGET_NOT_FOUND with { Message = "Không tìm thấy người dùng." });
        }

        return await CreateAsync(
            reporterUserId,
            ReportTargetType.USER,
            reportedUserId,
            request,
            cancellationToken);
    }

    public async Task<ContentReportResponse> ReportPostAsync(
        Guid reporterUserId,
        Guid postId,
        CreateReportRequest request,
        CancellationToken cancellationToken = default)
    {
        var post = await reportsRepository.FindPostAsync(postId, cancellationToken);
        if (post is null)
        {
            throw new BusinessException(ErrorCode.REPORT_POST_NOT_FOUND);
        }

        if (post.ContainerType == PostContainerType.GROUP)
        {
            var relationships = await userBlockService.GetAccessSnapshotAsync(
                reporterUserId,
                cancellationToken);
            var reporter = new PostViewerContext(
                reporterUserId,
                relationships.FriendUserIds,
                relationships.BlockedUserIds);
            if (!await groupPostAccessService.CanAccessPostAsync(post, reporter, cancellationToken))
            {
                throw new BusinessException(ErrorCode.REPORT_POST_NOT_FOUND);
            }
        }

        if (post.ContainerType == PostContainerType.PAGE &&
            !await pagePostAccessService.CanViewPageAsync(post.ContainerId, reporterUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.REPORT_POST_NOT_FOUND);
        }

        if (post.AuthorUserId == reporterUserId)
        {
            throw new BusinessException(ErrorCode.CANNOT_REPORT_OWN_CONTENT);
        }

        return await CreateAsync(reporterUserId, ReportTargetType.POST, postId, request, cancellationToken);
    }

    public async Task<ContentReportResponse> ReportPageAsync(
        Guid reporterUserId, Guid pageId, CreateReportRequest request, CancellationToken cancellationToken)
    {
        if (!await pagePostAccessService.CanViewPageAsync(pageId, reporterUserId, cancellationToken))
            throw new BusinessException(ErrorCode.REPORT_TARGET_NOT_FOUND with { Message = "Không tìm thấy trang." });
        if (await pagePostAccessService.GetRoleAsync(pageId, reporterUserId, cancellationToken) == PageRole.OWNER)
            throw new BusinessException(ErrorCode.VALIDATION_FAILED with { Message = "Bạn không thể báo cáo trang do mình sở hữu." });

        return await CreateAsync(reporterUserId, ReportTargetType.PAGE, pageId, request, cancellationToken);
    }

    public async Task<ContentReportResponse> ReportGroupAsync(
        Guid reporterUserId, Guid groupId, CreateReportRequest request, CancellationToken cancellationToken)
    {
        var group = await reportsRepository.FindGroupAsync(groupId, cancellationToken);
        if (group is null || !await groupPostAccessService.CanViewGroupAsync(group, reporterUserId, cancellationToken))
            throw new BusinessException(ErrorCode.REPORT_TARGET_NOT_FOUND with { Message = "Không tìm thấy nhóm." });
        if (group.OwnerUserId == reporterUserId)
            throw new BusinessException(ErrorCode.VALIDATION_FAILED with { Message = "Bạn không thể báo cáo nhóm do mình sở hữu." });

        return await CreateAsync(reporterUserId, ReportTargetType.GROUP, groupId, request, cancellationToken);
    }

    public async Task<ModerationSummaryResponse> GetModerationSummaryAsync(
        CancellationToken cancellationToken = default) =>
        new(
            await reportsRepository.CountPublishedPostsAsync(cancellationToken),
            await reportsRepository.CountPendingReportsAsync(cancellationToken));

    public async Task<PagedResponse<ModerationReportResponse>> GetReportsAsync(
        AdminReportPageRequest request,
        CancellationToken cancellationToken = default)
    {
        var status = request.Status;
        var offset = request.Offset;
        var limit = request.Limit;

        ContentReportStatus? parsedStatus = string.IsNullOrWhiteSpace(status)
            ? null : Enum.Parse<ContentReportStatus>(status, true);

        var reports = reportsRepository.QueryContentReports();
        if (parsedStatus is not null)
        {
            reports = reports.Where(report => report.Status == parsedStatus.Value);
        }

        var total = await reports.CountAsync(cancellationToken);
        var items = await reports
            .OrderByDescending(report => report.CreatedAtUtc)
            .ThenByDescending(report => report.Id)
            .Skip(offset)
            .Take(limit)
            .Select(report => AdminMapper.ToModerationReportResponse(report))
            .ToListAsync(cancellationToken);

        return new PagedResponse<ModerationReportResponse>(items, offset, limit, total);
    }

    public async Task<ModerationReportResponse> UpdateReportStatusAsync(
        Guid reportId,
        UpdateReportStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        var status = request.Status;

        var parsedStatus = Enum.Parse<ContentReportStatus>(status!, true);

        var report = await reportsRepository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null)
        {
            throw new BusinessException(ErrorCode.REPORT_TARGET_NOT_FOUND with { Message = "Không tìm thấy báo cáo." });
        }

        report.UpdateStatus(parsedStatus, DateTimeOffset.UtcNow);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return AdminMapper.ToModerationReportResponse(report);
    }

    private async Task<ContentReportResponse> CreateAsync(
        Guid reporterUserId,
        ReportTargetType targetType,
        Guid targetId,
        CreateReportRequest request,
        CancellationToken cancellationToken)
    {
        if (reporterUserId == targetId)
        {
            throw new BusinessException(ErrorCode.CANNOT_REPORT_OWN_CONTENT);
        }

        if (!TryParseReason(request.Reason, out var reason))
        {
            throw new BusinessException(ErrorCode.VALIDATION_FAILED with { Message = "Hãy chọn lý do báo cáo hợp lệ." });
        }

        var details = request.Details?.Trim();
        if (details?.Length > 500)
        {
            throw new BusinessException(ErrorCode.VALIDATION_FAILED with { Message = "Chi tiết báo cáo không được vượt quá 500 ký tự." });
        }

        var alreadyReported = await reportsRepository.HasAlreadyReportedAsync(reporterUserId, targetType, targetId, cancellationToken);
        if (alreadyReported)
        {
            throw new BusinessException(ErrorCode.ALREADY_REPORTED);
        }

        var report = new ContentReport(
            reporterUserId,
            targetType,
            targetId,
            reason,
            string.IsNullOrWhiteSpace(details) ? null : details,
            DateTimeOffset.UtcNow);
        await reportsRepository.InsertAsync(report, cancellationToken: cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        return AdminMapper.ToReportResponse(report);
    }

    private static bool TryParseReason(string? value, out ReportReason reason) =>
        EnumText.TryParse(value, true, out reason) && Enum.IsDefined(reason);
}
