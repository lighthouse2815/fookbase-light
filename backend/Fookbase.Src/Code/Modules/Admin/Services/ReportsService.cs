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
    ReportsRepository repository,
    FookbaseUnitOfWork unitOfWork,
    RelationshipQueryService relationshipQueries,
    GroupPostAccessService groupPostAccessService,
    PagePostAccessService pagePostAccessService,
    TimeProvider timeProvider)
{
    public async Task<ApplicationResult<ContentReportResponse>> ReportUserAsync(
        Guid reporterUserId,
        Guid reportedUserId,
        CreateReportRequest request,
        CancellationToken cancellationToken = default)
    {
        if (!await repository.UserExistsAsync(reportedUserId, cancellationToken))
        {
            return ApplicationResult<ContentReportResponse>.Failure(NotFound("The user was not found."));
        }

        return await CreateAsync(
            reporterUserId,
            ReportTargetType.USER,
            reportedUserId,
            request,
            cancellationToken);
    }

    public async Task<ApplicationResult<ContentReportResponse>> ReportPostAsync(
        Guid reporterUserId,
        Guid postId,
        CreateReportRequest request,
        CancellationToken cancellationToken = default)
    {
        var post = await repository.FindPostAsync(postId, cancellationToken);
        if (post is null)
        {
            return ApplicationResult<ContentReportResponse>.Failure(NotFound("The post was not found."));
        }

        if (post.ContainerType == PostContainerType.GROUP)
        {
            var relationships = await relationshipQueries.GetAccessSnapshotAsync(
                reporterUserId,
                cancellationToken);
            var reporter = new PostViewerContext(
                reporterUserId,
                relationships.FriendUserIds,
                relationships.BlockedUserIds);
            if (!await groupPostAccessService.CanAccessPostAsync(post, reporter, cancellationToken))
            {
                return ApplicationResult<ContentReportResponse>.Failure(NotFound("The post was not found."));
            }
        }

        if (post.ContainerType == PostContainerType.PAGE &&
            !await pagePostAccessService.CanViewPageAsync(post.ContainerId, reporterUserId, cancellationToken))
        {
            return ApplicationResult<ContentReportResponse>.Failure(NotFound("The post was not found."));
        }

        if (post.AuthorUserId == reporterUserId)
        {
            return ApplicationResult<ContentReportResponse>.Failure(Validation(
                "You cannot report your own account or content."));
        }

        return await CreateAsync(reporterUserId, ReportTargetType.POST, postId, request, cancellationToken);
    }

    public async Task<ApplicationResult<ContentReportResponse>> ReportPageAsync(
        Guid reporterUserId, Guid pageId, CreateReportRequest request, CancellationToken cancellationToken)
    {
        if (!await pagePostAccessService.CanViewPageAsync(pageId, reporterUserId, cancellationToken))
            return ApplicationResult<ContentReportResponse>.Failure(NotFound("The page was not found."));
        if (await pagePostAccessService.GetRoleAsync(pageId, reporterUserId, cancellationToken) == PageRole.OWNER)
            return ApplicationResult<ContentReportResponse>.Failure(Validation("You cannot report your own page."));

        return await CreateAsync(reporterUserId, ReportTargetType.PAGE, pageId, request, cancellationToken);
    }

    public async Task<ApplicationResult<ContentReportResponse>> ReportGroupAsync(
        Guid reporterUserId, Guid groupId, CreateReportRequest request, CancellationToken cancellationToken)
    {
        var group = await repository.FindGroupAsync(groupId, cancellationToken);
        if (group is null || !await groupPostAccessService.CanViewGroupAsync(group, reporterUserId, cancellationToken))
            return ApplicationResult<ContentReportResponse>.Failure(NotFound("The group was not found."));
        if (group.OwnerUserId == reporterUserId)
            return ApplicationResult<ContentReportResponse>.Failure(Validation("You cannot report your own group."));

        return await CreateAsync(reporterUserId, ReportTargetType.GROUP, groupId, request, cancellationToken);
    }

    public async Task<ModerationSummaryResponse> GetModerationSummaryAsync(
        CancellationToken cancellationToken = default) =>
        new(
            await repository.CountPublishedPostsAsync(cancellationToken),
            await repository.CountPendingReportsAsync(cancellationToken));

    public async Task<ApplicationResult<PagedResponse<ModerationReportResponse>>> GetReportsAsync(
        string? status,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        ContentReportStatus? parsedStatus = string.IsNullOrWhiteSpace(status)
            ? null : Enum.Parse<ContentReportStatus>(status, true);

        var reports = repository.QueryContentReports();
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

        return ApplicationResult<PagedResponse<ModerationReportResponse>>.Success(
            new PagedResponse<ModerationReportResponse>(items, offset, limit, total));
    }

    public async Task<ApplicationResult<ModerationReportResponse>> UpdateReportStatusAsync(
        Guid reportId,
        string? status,
        CancellationToken cancellationToken = default)
    {
        var parsedStatus = Enum.Parse<ContentReportStatus>(status!, true);

        var report = await repository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null)
        {
            return ApplicationResult<ModerationReportResponse>.Failure(NotFound("The report was not found."));
        }

        report.UpdateStatus(parsedStatus, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<ModerationReportResponse>.Success(AdminMapper.ToModerationReportResponse(report));
    }

    private async Task<ApplicationResult<ContentReportResponse>> CreateAsync(
        Guid reporterUserId,
        ReportTargetType targetType,
        Guid targetId,
        CreateReportRequest request,
        CancellationToken cancellationToken)
    {
        if (reporterUserId == targetId)
        {
            return ApplicationResult<ContentReportResponse>.Failure(Validation(
                "You cannot report your own account or content."));
        }

        if (!TryParseReason(request.Reason, out var reason))
        {
            return ApplicationResult<ContentReportResponse>.Failure(Validation(
                "A valid report reason is required."));
        }

        var details = request.Details?.Trim();
        if (details?.Length > 500)
        {
            return ApplicationResult<ContentReportResponse>.Failure(Validation(
                "Report details cannot exceed 500 characters."));
        }

        var alreadyReported = await repository.HasAlreadyReportedAsync(reporterUserId, targetType, targetId, cancellationToken);
        if (alreadyReported)
        {
            return ApplicationResult<ContentReportResponse>.Failure(new ApplicationError(
                "already_reported",
                "You have already reported this content.",
                ApplicationErrorType.CONFLICT));
        }

        var report = new ContentReport(
            reporterUserId,
            targetType,
            targetId,
            reason,
            string.IsNullOrWhiteSpace(details) ? null : details,
            timeProvider.GetUtcNow());
        await repository.InsertAsync(report, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return ApplicationResult<ContentReportResponse>.Success(AdminMapper.ToReportResponse(report));
    }

    private static bool TryParseReason(string? value, out ReportReason reason) =>
        EnumText.TryParse(value, true, out reason) && Enum.IsDefined(reason);

    private static ApplicationError Validation(string message) =>
        new(ErrorCode.VALIDATION_FAILED, message, ApplicationErrorType.VALIDATION);

    private static ApplicationError NotFound(string message) =>
        new("report_target_not_found", message, ApplicationErrorType.NOT_FOUND);
}
