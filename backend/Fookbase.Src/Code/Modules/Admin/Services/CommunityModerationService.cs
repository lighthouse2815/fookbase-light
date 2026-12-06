using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Admin.DTOs.Requests;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.Admin.Mappers;
using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class CommunityModerationService(
    AdminRepository adminRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork)
{
    public async Task<PagedResponse<AdminCommunityResponse>> GetCommunitiesAsync(
        ReportTargetType targetType, AdminCommunityPageRequest request, CancellationToken cancellationToken)
    {
        var communities = adminRepository.QueryCommunities(targetType);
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
        ModerationService.LoadHistoryAsync(adminRepository.QueryTargetModerationHistory(targetType, targetId),
            request.Cursor, request.Limit, cancellationToken);

    public Task<ModerationActionResponse> SetRestrictionAsync(
        Guid moderatorUserId, ReportTargetType targetType, Guid targetId, UpdateCommunityRestrictionRequest request,
        CancellationToken cancellationToken) =>
        SetRestrictionAsync(moderatorUserId, targetType, targetId, request.Restricted!.Value,
            request.Reason, request.InternalNote, null, cancellationToken);

    public async Task<ModerationActionResponse> RestrictFromReportAsync(
        Guid moderatorUserId, Guid reportId, ModerationReasonRequest request, CancellationToken cancellationToken)
    {
        var report = await adminRepository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null)
            throw new BusinessException(ErrorCode.REPORT_NOT_FOUND);
        if (report.TargetType is not (ReportTargetType.PAGE or ReportTargetType.GROUP))
            throw new BusinessException(ErrorCode.INVALID_COMMUNITY_REPORT);
        if (report.Status is not (ContentReportStatus.PENDING or ContentReportStatus.REVIEWED))
            throw new BusinessException(ErrorCode.REPORT_ALREADY_CLOSED);

        return await SetRestrictionAsync(moderatorUserId, report.TargetType, report.TargetId, true,
            request.Reason, request.InternalNote, report, cancellationToken);
    }

    private async Task<ModerationActionResponse> SetRestrictionAsync(
        Guid moderatorUserId, ReportTargetType targetType, Guid targetId, bool restricted,
        string? reason, string? internalNote, ContentReport? report, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new BusinessException(ErrorCode.MODERATION_REASON_REQUIRED);

        var now = DateTimeOffset.UtcNow;
        Guid ownerUserId;
        ModerationActionType actionType;
        if (targetType == ReportTargetType.PAGE)
        {
            var page = await adminRepository.FindPageForModerationAsync(targetId, cancellationToken);
            if (page is null)
                throw new BusinessException(ErrorCode.PAGE_NOT_FOUND);
            if ((page.ModerationRestrictedAtUtc is not null) == restricted && report is null)
                throw new BusinessException(ErrorCode.COMMUNITY_RESTRICTION_CONFLICT);

            ownerUserId = page.Members.FirstOrDefault()?.UserId ?? page.CreatedByUserId;
            actionType = restricted ? ModerationActionType.HIDE_PAGE : ModerationActionType.RESTORE_PAGE;
            page.SetModerationRestriction(restricted, now);
        }
        else
        {
            var group = await adminRepository.FindGroupForModerationAsync(targetId, cancellationToken);
            if (group is null)
                throw new BusinessException(ErrorCode.GROUP_NOT_FOUND);
            if ((group.ModerationRestrictedAtUtc is not null) == restricted && report is null)
                throw new BusinessException(ErrorCode.COMMUNITY_RESTRICTION_CONFLICT);

            ownerUserId = group.OwnerUserId;
            actionType = restricted ? ModerationActionType.LOCK_GROUP : ModerationActionType.UNLOCK_GROUP;
            group.SetModerationRestriction(restricted, now);
        }

        report?.UpdateStatus(ContentReportStatus.RESOLVED, now);
        var action = new ModerationAction(report?.Id, moderatorUserId, ownerUserId, targetType, targetId,
            actionType, reason, internalNote, now);
        await adminRepository.InsertAsync(action, cancellationToken: cancellationToken);
        try
        {
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new BusinessException(ErrorCode.COMMUNITY_RESTRICTION_CONFLICT);
        }

        return AdminMapper.ToActionResponse(action);
    }
}
