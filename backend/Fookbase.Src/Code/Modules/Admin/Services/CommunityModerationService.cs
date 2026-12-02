using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Admin.DTOs.Requests;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.Admin.Mappers;
using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class CommunityModerationService(
    AdminRepository repository,
    FookbaseUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task<PagedResponse<AdminCommunityResponse>> GetCommunitiesAsync(
        ReportTargetType targetType, AdminCommunityPageRequest request, CancellationToken cancellationToken)
    {
        var communities = repository.QueryCommunities(targetType);
        if (!string.IsNullOrWhiteSpace(request.Query))
        {
            var query = request.Query.Trim().ToLowerInvariant();
            communities = communities.Where(item => item.Name.ToLower().Contains(query) ||
                (item.Username != null && item.Username.ToLower().Contains(query)) ||
                (item.OwnerUsername != null && item.OwnerUsername.ToLower().Contains(query)));
        }

        var total = await communities.CountAsync(cancellationToken);
        var items = await communities.OrderBy(item => item.Name).ThenBy(item => item.Id)
            .Skip(request.Offset).Take(request.Limit).ToListAsync(cancellationToken);
        return new(items, request.Offset, request.Limit, total);
    }

    public Task<ModerationActionPageResponse> GetHistoryAsync(
        ReportTargetType targetType, Guid targetId, ModerationHistoryRequest request, CancellationToken cancellationToken) =>
        ModerationService.LoadHistoryAsync(repository.QueryTargetModerationHistory(targetType, targetId),
            request.Cursor, request.Limit, cancellationToken);

    public Task<ApplicationResult<ModerationActionResponse>> SetRestrictionAsync(
        Guid moderatorUserId, ReportTargetType targetType, Guid targetId, UpdateCommunityRestrictionRequest request,
        CancellationToken cancellationToken) =>
        SetRestrictionAsync(moderatorUserId, targetType, targetId, request.Restricted!.Value,
            request.Reason, request.InternalNote, null, cancellationToken);

    public async Task<ApplicationResult<ModerationActionResponse>> RestrictFromReportAsync(
        Guid moderatorUserId, Guid reportId, ModerationReasonRequest request, CancellationToken cancellationToken)
    {
        var report = await repository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null)
            return Failure("report_not_found", "The report was not found.", ApplicationErrorType.NOT_FOUND);
        if (report.TargetType is not (ReportTargetType.PAGE or ReportTargetType.GROUP))
            return Failure("invalid_community_report", "Only reports about pages or groups can restrict a community.", ApplicationErrorType.VALIDATION);
        if (report.Status is not (ContentReportStatus.PENDING or ContentReportStatus.REVIEWED))
            return Failure("report_already_closed", "The report has already been closed.", ApplicationErrorType.CONFLICT);

        return await SetRestrictionAsync(moderatorUserId, report.TargetType, report.TargetId, true,
            request.Reason, request.InternalNote, report, cancellationToken);
    }

    private async Task<ApplicationResult<ModerationActionResponse>> SetRestrictionAsync(
        Guid moderatorUserId, ReportTargetType targetType, Guid targetId, bool restricted,
        string? reason, string? internalNote, ContentReport? report, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
            return Failure("moderation_reason_required", "A moderation reason is required.", ApplicationErrorType.VALIDATION);

        var now = timeProvider.GetUtcNow();
        Guid ownerUserId;
        ModerationActionType actionType;
        if (targetType == ReportTargetType.PAGE)
        {
            var page = await repository.FindPageForModerationAsync(targetId, cancellationToken);
            if (page is null)
                return Failure("page_not_found", "The page was not found.", ApplicationErrorType.NOT_FOUND);
            if ((page.ModerationRestrictedAtUtc is not null) == restricted && report is null)
                return RestrictionConflict();

            ownerUserId = page.Members.FirstOrDefault()?.UserId ?? page.CreatedByUserId;
            actionType = restricted ? ModerationActionType.HIDE_PAGE : ModerationActionType.RESTORE_PAGE;
            page.SetModerationRestriction(restricted, now);
        }
        else
        {
            var group = await repository.FindGroupForModerationAsync(targetId, cancellationToken);
            if (group is null)
                return Failure("group_not_found", "The group was not found.", ApplicationErrorType.NOT_FOUND);
            if ((group.ModerationRestrictedAtUtc is not null) == restricted && report is null)
                return RestrictionConflict();

            ownerUserId = group.OwnerUserId;
            actionType = restricted ? ModerationActionType.LOCK_GROUP : ModerationActionType.UNLOCK_GROUP;
            group.SetModerationRestriction(restricted, now);
        }

        report?.UpdateStatus(ContentReportStatus.RESOLVED, now);
        var action = new ModerationAction(report?.Id, moderatorUserId, ownerUserId, targetType, targetId,
            actionType, reason, internalNote, now);
        await repository.InsertAsync(action, cancellationToken: cancellationToken);
        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return RestrictionConflict();
        }

        return ApplicationResult<ModerationActionResponse>.Success(AdminMapper.ToActionResponse(action));
    }

    private static ApplicationResult<ModerationActionResponse> RestrictionConflict() =>
        Failure("community_restriction_conflict", "The moderation state has changed. Refresh and try again.", ApplicationErrorType.CONFLICT);

    private static ApplicationResult<ModerationActionResponse> Failure(string code, string message, ApplicationErrorType type) =>
        ApplicationResult<ModerationActionResponse>.Failure(new ApplicationError(code, message, type));
}
