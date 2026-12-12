using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Admin.Mappers;
using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Admin.Common;
using Fookbase.Api.Modules.Admin.DTOs.Requests;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Shared.ErrorHandling;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Services;
using Fookbase.Api.Modules.Media.DTOs.Responses;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class ModerationService(
    AdminRepository adminRepository,
    AuthSessionService authSessionService,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    UserManager<User> userManager,
    PostsService postsService,
    MediaReadService mediaRead,
    NotificationService notificationService)
{
    public const int MaximumPageSize = 100;

    public async Task<ReportDetailResponse> GetReportAsync(Guid reportId, CancellationToken cancellationToken = default)
    {
        var report = await adminRepository.FindReportAsync(reportId, cancellationToken);
        if (report is null) throw new BusinessException(ErrorCode.MODERATION_REPORT_NOT_FOUND);
        var (subjectUserId, preview) = report.TargetType is ReportTargetType.PAGE or ReportTargetType.GROUP
            ? await GetCommunityTargetAsync(report, cancellationToken)
            : (await GetSubjectUserIdAsync(report, cancellationToken), await GetTargetPreviewAsync(report, cancellationToken));
        var actions = await adminRepository.QueryActionsForReport(report, subjectUserId)
            .Select(action => AdminMapper.ToActionResponse(action)).ToListAsync(cancellationToken);
        var count = await adminRepository.CountTargetReportsAsync(report, cancellationToken);
        var postMedia = report.TargetType == ReportTargetType.POST && preview is not null
            ? (await adminRepository.LoadReportedPostMediaAsync(report.TargetId, cancellationToken))
                .Select(asset => mediaRead.BuildReadUrl(asset, poster: false)).OfType<MediaReadUrlResponse>().ToArray()
            : [];
        return AdminMapper.ToReportDetailResponse(
            report, preview, subjectUserId, actions, count, postMedia);
    }

    public async Task<ModerationQueuePageResponse> GetQueueAsync(AdminReportPageRequest request, CancellationToken cancellationToken = default)
    {
        var status = request.Status;
        var targetType = request.TargetType;
        var cursorValue = request.Cursor;
        var limit = request.Limit;

        var cursor = TimestampCursor.DecodeOrNull(cursorValue);
        ContentReportStatus? parsedStatus = string.IsNullOrWhiteSpace(status) ? null : Enum.Parse<ContentReportStatus>(status, true);
        ReportTargetType? parsedTarget = string.IsNullOrWhiteSpace(targetType) ? null : Enum.Parse<ReportTargetType>(targetType, true);
        var query = adminRepository.QueryContentReports();
        if (parsedStatus is not null) query = query.Where(report => report.Status == parsedStatus);
        if (parsedTarget is not null) query = query.Where(report => report.TargetType == parsedTarget);
        if (cursor is not null) query = query.Where(report => report.CreatedAtUtc > cursor.CreatedAtUtc || (report.CreatedAtUtc == cursor.CreatedAtUtc && report.Id.CompareTo(cursor.Id) > 0));
        var reports = await query.OrderBy(report => report.CreatedAtUtc).ThenBy(report => report.Id).Take(limit + 1).ToListAsync(cancellationToken);
        var page = reports.Take(limit).ToArray();
        var reportCounts = page.Length == 0 ? new Dictionary<(ReportTargetType, Guid), int>() : await adminRepository.LoadReportCountsAsync(page, cancellationToken);
        var userIds = page.Where(report => report.TargetType == ReportTargetType.USER).Select(report => report.TargetId).ToArray();
        var postIds = page.Where(report => report.TargetType == ReportTargetType.POST).Select(report => report.TargetId).ToArray();
        var users = userIds.Length == 0 ? new Dictionary<Guid, string?>() : await adminRepository.LoadUsersAsync(userIds, cancellationToken);
        var posts = postIds.Length == 0 ? new Dictionary<Guid, (Guid AuthorUserId, string Content)>() : await adminRepository.LoadPostsAsync(postIds, cancellationToken);
        var pageIds = page.Where(report => report.TargetType == ReportTargetType.PAGE).Select(report => report.TargetId).ToArray();
        var groupIds = page.Where(report => report.TargetType == ReportTargetType.GROUP).Select(report => report.TargetId).ToArray();
        var pages = pageIds.Length == 0 ? [] : await adminRepository.LoadCommunityReportTargetsAsync(ReportTargetType.PAGE, pageIds, cancellationToken);
        var groups = groupIds.Length == 0 ? [] : await adminRepository.LoadCommunityReportTargetsAsync(ReportTargetType.GROUP, groupIds, cancellationToken);
        var items = new List<ModerationQueueReportResponse>(page.Length);
        foreach (var report in page)
        {
            var (subjectUserId, preview) = report.TargetType switch
            {
                ReportTargetType.USER when users.TryGetValue(report.TargetId, out var username) => ((Guid?)report.TargetId, username),
                ReportTargetType.POST when posts.TryGetValue(report.TargetId, out var post) => ((Guid?)post.AuthorUserId, post.Content),
                ReportTargetType.PAGE when pages.TryGetValue(report.TargetId, out var pageTarget) => ((Guid?)pageTarget.OwnerUserId, pageTarget.Name),
                ReportTargetType.GROUP when groups.TryGetValue(report.TargetId, out var groupTarget) => ((Guid?)groupTarget.OwnerUserId, groupTarget.Name),
                _ => ((Guid?)null, (string?)null)
            };
            if (preview is { Length: > 160 }) preview = preview[..160];
            items.Add(AdminMapper.ToQueueReportResponse(report, preview, subjectUserId,
                reportCounts.GetValueOrDefault((report.TargetType, report.TargetId))));
        }
        return new(items, reports.Count > limit ? new TimestampCursor(page[^1].CreatedAtUtc, page[^1].Id).Encode() : null);
    }

    public async Task<ModerationActionResponse> DismissReportAsync(Guid moderatorUserId, Guid reportId,
        DismissReportRequest request, CancellationToken cancellationToken = default)
    {
        var reason = request.Reason;
        var internalNote = request.InternalNote;

        var report = await adminRepository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null) throw new BusinessException(ErrorCode.MODERATION_REPORT_NOT_FOUND);
        var existing = await adminRepository.FindDismissActionAsync(reportId, cancellationToken);
        if (existing is not null) return AdminMapper.ToActionResponse(existing);
        var subjectUserId = await GetSubjectUserIdAsync(report, cancellationToken);
        if (subjectUserId is null) throw new BusinessException(ErrorCode.MODERATION_TARGET_NOT_FOUND);
        var now = DateTimeOffset.UtcNow;
        report.UpdateStatus(ContentReportStatus.DISMISSED, now);
        var action = new ModerationAction(report.Id, moderatorUserId, subjectUserId.Value, report.TargetType, report.TargetId,
            ModerationActionType.DISMISS_REPORT, reason ?? "No violation found.", internalNote, now);
        await adminRepository.InsertAsync(action, cancellationToken: cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return AdminMapper.ToActionResponse(action);
    }

    public async Task<ModerationActionResponse> RemoveReportedContentAsync(Guid moderatorUserId, Guid reportId,
        ModerationReasonRequest request, CancellationToken cancellationToken = default)
    {
        var reason = request.Reason;
        var internalNote = request.InternalNote;

        var report = await adminRepository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null) throw new BusinessException(ErrorCode.MODERATION_REPORT_NOT_FOUND);
        if (report.TargetType != ReportTargetType.POST) throw new BusinessException(ErrorCode.MODERATION_VALIDATION_FAILED with { Message = "Thao tác này chỉ áp dụng cho bài viết bị báo cáo." });
        var post = await adminRepository.FindPostAsync(report, cancellationToken);
        if (post is null) throw new BusinessException(ErrorCode.MODERATION_TARGET_NOT_FOUND with { Message = "Không tìm thấy bài viết bị báo cáo." });
        var now = DateTimeOffset.UtcNow;
        if (post.DeletedAtUtc is null)
        {
            var removed = await postsService.DeletePostForModerationAsync(post.Id, cancellationToken);
            if (!removed.Succeeded) throw new BusinessException(ErrorCode.MODERATION_VALIDATION_FAILED with { Message = "Không thể gỡ bài viết bị báo cáo." });
        }
        report.UpdateStatus(ContentReportStatus.REVIEWED, now);
        var action = new ModerationAction(report.Id, moderatorUserId, post.AuthorUserId, report.TargetType, report.TargetId,
            ModerationActionType.REMOVE_POST, reason ?? "Content violated community rules.", internalNote, now);
        await adminRepository.InsertAsync(action, cancellationToken: cancellationToken);
        var notification = await notificationService.QueueAsync(post.AuthorUserId, null, NotificationType.ACCOUNT_WARNING, null, null, cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null) await notificationService.PublishAsync(notification, cancellationToken);
        return AdminMapper.ToActionResponse(action);
    }

    public async Task<ModerationActionResponse> WarnReportedUserAsync(Guid moderatorUserId, Guid reportId,
        ModerationReasonRequest request, CancellationToken cancellationToken = default)
    {
        var reason = request.Reason;
        var internalNote = request.InternalNote;

        var report = await adminRepository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null) throw new BusinessException(ErrorCode.MODERATION_REPORT_NOT_FOUND);
        var subjectUserId = await GetSubjectUserIdAsync(report, cancellationToken)
            ?? throw new BusinessException(ErrorCode.MODERATION_TARGET_NOT_FOUND);
        return await WarnUserAsync(moderatorUserId, subjectUserId, report, reason, internalNote, cancellationToken);
    }

    public async Task<ModerationActionResponse> WarnUserAsync(Guid moderatorUserId, Guid userId,
        ModerationReasonRequest request, CancellationToken cancellationToken = default) =>
        await WarnUserAsync(moderatorUserId, userId, null, request.Reason, request.InternalNote, cancellationToken);

    public async Task<ModerationActionResponse> SuspendReportedUserAsync(Guid moderatorUserId, Guid reportId,
        SuspendUserRequest request, CancellationToken cancellationToken)
    {
        var detail = await GetReportAsync(reportId, cancellationToken);
        var userId = detail.SubjectUserId ?? throw new BusinessException(ErrorCode.NOT_FOUND);
        return await SuspendUserAsync(moderatorUserId, userId, request, cancellationToken);
    }

    public async Task<ModerationActionResponse> SuspendUserAsync(Guid moderatorUserId, Guid userId,
        SuspendUserRequest request, CancellationToken cancellationToken = default)
    {
        var reason = request.Reason;
        var durationHours = request.DurationHours;
        var suspendedUntilUtc = request.SuspendedUntilUtc;
        var internalNote = request.InternalNote;

        if (moderatorUserId == userId) throw new BusinessException(ErrorCode.MODERATION_ACTION_FORBIDDEN with { Message = "Quản trị viên không thể đình chỉ tài khoản của chính mình." });
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) throw new BusinessException(ErrorCode.MODERATION_USER_NOT_FOUND);
        var now = DateTimeOffset.UtcNow;
        var until = suspendedUntilUtc ?? now.AddHours(durationHours!.Value);
        user.Suspend(until, now);
        var action = new ModerationAction(null, moderatorUserId, userId, ReportTargetType.USER, userId,
            ModerationActionType.SUSPEND_USER, reason ?? "Account temporarily suspended.", internalNote, now, until);
        return await SaveRestrictionAsync(action, userId, now, cancellationToken);
    }

    public async Task<ModerationActionResponse> DisableUserAsync(Guid moderatorUserId, Guid userId,
        ModerationReasonRequest request, CancellationToken cancellationToken = default)
    {
        var reason = request.Reason;
        var internalNote = request.InternalNote;

        if (moderatorUserId == userId) throw new BusinessException(ErrorCode.MODERATION_ACTION_FORBIDDEN with { Message = "Quản trị viên không thể vô hiệu hóa tài khoản của chính mình." });
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) throw new BusinessException(ErrorCode.MODERATION_USER_NOT_FOUND);
        var now = DateTimeOffset.UtcNow;
        user.DisableByModeration(now);
        var action = new ModerationAction(null, moderatorUserId, userId, ReportTargetType.USER, userId,
            ModerationActionType.DISABLE_USER, reason ?? "Account disabled.", internalNote, now);
        return await SaveRestrictionAsync(action, userId, now, cancellationToken);
    }

    public async Task<ModerationActionResponse> UnsuspendUserAsync(Guid moderatorUserId, Guid userId,
        ModerationReasonRequest request, CancellationToken cancellationToken = default) =>
        await ReverseAccountActionAsync(moderatorUserId, userId, false, request.Reason, request.InternalNote, cancellationToken);

    public async Task<ModerationActionResponse> EnableUserAsync(Guid moderatorUserId, Guid userId,
        ModerationReasonRequest request, CancellationToken cancellationToken = default) =>
        await ReverseAccountActionAsync(moderatorUserId, userId, true, request.Reason, request.InternalNote, cancellationToken);

    public async Task<UserModerationStateResponse> GetStateAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var user = await adminRepository.QueryUsers().SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
        return new UserModerationStateResponse(userId, user?.WarningCount ?? 0, user?.SuspendedUntilUtc,
            user?.ModerationDisabledAtUtc, user?.ModerationUpdatedAtUtc ?? DateTimeOffset.UtcNow);
    }

    public Task<ModerationActionPageResponse> GetHistoryAsync(Guid userId, ModerationHistoryRequest request, CancellationToken cancellationToken = default) =>
        LoadHistoryAsync(adminRepository.QueryUserModerationHistory(userId), request.Cursor, request.Limit, cancellationToken);

    internal static async Task<ModerationActionPageResponse> LoadHistoryAsync(
        IQueryable<ModerationAction> query, string? cursorValue, int limit, CancellationToken cancellationToken)
    {
        var cursor = TimestampCursor.DecodeOrNull(cursorValue);
        if (cursor is not null) query = query.Where(action => action.CreatedAtUtc < cursor.CreatedAtUtc || (action.CreatedAtUtc == cursor.CreatedAtUtc && action.Id.CompareTo(cursor.Id) < 0));
        var candidates = await query.OrderByDescending(action => action.CreatedAtUtc).ThenByDescending(action => action.Id).Take(limit + 1).ToListAsync(cancellationToken);
        var items = candidates.Take(limit).Select(AdminMapper.ToActionResponse).ToArray();
        return new(items, candidates.Count > limit ? new TimestampCursor(candidates[limit - 1].CreatedAtUtc, candidates[limit - 1].Id).Encode() : null);
    }

    private async Task<ModerationActionResponse> WarnUserAsync(Guid moderatorUserId, Guid userId, ContentReport? report,
        string? reason, string? internalNote, CancellationToken cancellationToken)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new BusinessException(ErrorCode.MODERATION_USER_NOT_FOUND);
        var now = DateTimeOffset.UtcNow;
        user.Warn(now);
        report?.UpdateStatus(ContentReportStatus.REVIEWED, now);
        var targetType = report?.TargetType ?? ReportTargetType.USER;
        var targetId = report?.TargetId ?? userId;
        var action = new ModerationAction(report?.Id, moderatorUserId, userId, targetType, targetId,
            ModerationActionType.WARN_USER, reason ?? "Account warning.", internalNote, now);
        await adminRepository.InsertAsync(action, cancellationToken: cancellationToken);
        var notification = await notificationService.QueueAsync(userId, null, NotificationType.ACCOUNT_WARNING, null, null, cancellationToken);
        await SaveAccountModerationAsync(cancellationToken);
        if (notification is not null) await notificationService.PublishAsync(notification, cancellationToken);
        return AdminMapper.ToActionResponse(action);
    }

    private async Task<ModerationActionResponse> ReverseAccountActionAsync(Guid moderatorUserId, Guid userId, bool enable,
        string? reason, string? internalNote, CancellationToken cancellationToken)
    {
        if (moderatorUserId == userId) throw new BusinessException(ErrorCode.MODERATION_ACTION_FORBIDDEN with { Message = "Quản trị viên không thể thay đổi trạng thái kiểm duyệt của chính mình." });
        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new BusinessException(ErrorCode.MODERATION_USER_NOT_FOUND);
        var now = DateTimeOffset.UtcNow;
        if (enable) user.ClearModerationDisable(now); else user.Unsuspend(now);
        var action = new ModerationAction(null, moderatorUserId, userId, ReportTargetType.USER, userId,
            enable ? ModerationActionType.ENABLE_USER : ModerationActionType.UNSUSPEND_USER,
            reason ?? (enable ? "Account enabled." : "Account suspension cleared."), internalNote, now);
        await adminRepository.InsertAsync(action, cancellationToken: cancellationToken);
        await SaveAccountModerationAsync(cancellationToken);
        return AdminMapper.ToActionResponse(action);
    }

    private async Task<ModerationActionResponse> SaveRestrictionAsync(
        ModerationAction action, Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await adminRepository.InsertAsync(action, cancellationToken: cancellationToken);
        await SaveAccountModerationAsync(cancellationToken);
        await authSessionService.RevokeAllSessionsAsync(userId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return AdminMapper.ToActionResponse(action);
    }

    private async Task SaveAccountModerationAsync(CancellationToken cancellationToken)
    {
        try
        {
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new BusinessException(ErrorCode.ACCOUNT_UPDATE_CONFLICT, innerException: exception);
        }
    }

    private async Task<Guid?> GetSubjectUserIdAsync(ContentReport report, CancellationToken cancellationToken) => report.TargetType switch
    {
        ReportTargetType.USER => await adminRepository.FindUserSubjectIdAsync(report, cancellationToken),
        ReportTargetType.POST => await adminRepository.FindPostAuthorIdAsync(report, cancellationToken),
        ReportTargetType.PAGE or ReportTargetType.GROUP => (await GetCommunityTargetAsync(report, cancellationToken)).OwnerUserId,
        _ => null
    };

    private async Task<(Guid? OwnerUserId, string? Name)> GetCommunityTargetAsync(
        ContentReport report, CancellationToken cancellationToken)
    {
        var targets = await adminRepository.LoadCommunityReportTargetsAsync(report.TargetType, [report.TargetId], cancellationToken);
        return targets.TryGetValue(report.TargetId, out var target) ? (target.OwnerUserId, target.Name) : (null, null);
    }

    private async Task<string?> GetTargetPreviewAsync(ContentReport report, CancellationToken cancellationToken)
    {
        if (report.TargetType == ReportTargetType.USER)
            return await adminRepository.FindReportedUsernameAsync(report, cancellationToken);
        if (report.TargetType != ReportTargetType.POST) return null;
        return await adminRepository.FindReportedPostContentAsync(report, cancellationToken);
    }
}
