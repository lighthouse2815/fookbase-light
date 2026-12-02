using Fookbase.Api.Modules.Admin.Mappers;
using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Admin.Common;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Posts.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class ModerationService(
    AdminRepository repository,
    FookbaseUnitOfWork unitOfWork,
    UserManager<User> userManager,
    PostsService postsService,
    NotificationService notificationService,
    TimeProvider timeProvider)
{
    public const int MaximumPageSize = 100;

    public async Task<ApplicationResult<ReportDetailResponse>> GetReportAsync(Guid reportId, CancellationToken cancellationToken = default)
    {
        var report = await repository.FindReportAsync(reportId, cancellationToken);
        if (report is null) return ApplicationResult<ReportDetailResponse>.Failure(NotFound("The report was not found."));
        var (subjectUserId, preview) = report.TargetType is ReportTargetType.PAGE or ReportTargetType.GROUP
            ? await GetCommunityTargetAsync(report, cancellationToken)
            : (await GetSubjectUserIdAsync(report, cancellationToken), await GetTargetPreviewAsync(report, cancellationToken));
        var actions = await repository.QueryActionsForReport(report, subjectUserId)
            .Select(action => AdminMapper.ToActionResponse(action)).ToListAsync(cancellationToken);
        var count = await repository.CountTargetReportsAsync(report, cancellationToken);
        return ApplicationResult<ReportDetailResponse>.Success(AdminMapper.ToReportDetailResponse(
            report, preview, subjectUserId, actions, count));
    }

    public async Task<ApplicationResult<ModerationQueuePageResponse>> GetQueueAsync(string? status, string? targetType,
        string? cursorValue, int limit, CancellationToken cancellationToken = default)
    {
        var cursor = TimestampCursor.DecodeOrNull(cursorValue);
        ContentReportStatus? parsedStatus = string.IsNullOrWhiteSpace(status) ? null : Enum.Parse<ContentReportStatus>(status, true);
        ReportTargetType? parsedTarget = string.IsNullOrWhiteSpace(targetType) ? null : Enum.Parse<ReportTargetType>(targetType, true);
        var query = repository.QueryContentReports();
        if (parsedStatus is not null) query = query.Where(report => report.Status == parsedStatus);
        if (parsedTarget is not null) query = query.Where(report => report.TargetType == parsedTarget);
        if (cursor is not null) query = query.Where(report => report.CreatedAtUtc > cursor.CreatedAtUtc || (report.CreatedAtUtc == cursor.CreatedAtUtc && report.Id.CompareTo(cursor.Id) > 0));
        var reports = await query.OrderBy(report => report.CreatedAtUtc).ThenBy(report => report.Id).Take(limit + 1).ToListAsync(cancellationToken);
        var page = reports.Take(limit).ToArray();
        var reportCounts = page.Length == 0 ? new Dictionary<(ReportTargetType, Guid), int>() : await repository.LoadReportCountsAsync(page, cancellationToken);
        var userIds = page.Where(report => report.TargetType == ReportTargetType.USER).Select(report => report.TargetId).ToArray();
        var postIds = page.Where(report => report.TargetType == ReportTargetType.POST).Select(report => report.TargetId).ToArray();
        var users = userIds.Length == 0 ? new Dictionary<Guid, string?>() : await repository.LoadUsersAsync(userIds, cancellationToken);
        var posts = postIds.Length == 0 ? new Dictionary<Guid, (Guid AuthorUserId, string Content)>() : await repository.LoadPostsAsync(postIds, cancellationToken);
        var pageIds = page.Where(report => report.TargetType == ReportTargetType.PAGE).Select(report => report.TargetId).ToArray();
        var groupIds = page.Where(report => report.TargetType == ReportTargetType.GROUP).Select(report => report.TargetId).ToArray();
        var pages = pageIds.Length == 0 ? [] : await repository.LoadCommunityReportTargetsAsync(ReportTargetType.PAGE, pageIds, cancellationToken);
        var groups = groupIds.Length == 0 ? [] : await repository.LoadCommunityReportTargetsAsync(ReportTargetType.GROUP, groupIds, cancellationToken);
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
        return ApplicationResult<ModerationQueuePageResponse>.Success(new(items, reports.Count > limit ? new TimestampCursor(page[^1].CreatedAtUtc, page[^1].Id).Encode() : null));
    }

    public async Task<ApplicationResult<ModerationActionResponse>> DismissReportAsync(Guid moderatorUserId, Guid reportId,
        string? reason, string? internalNote, CancellationToken cancellationToken = default)
    {
        var report = await repository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null) return ApplicationResult<ModerationActionResponse>.Failure(NotFound("The report was not found."));
        var existing = await repository.FindDismissActionAsync(reportId, cancellationToken);
        if (existing is not null) return ApplicationResult<ModerationActionResponse>.Success(AdminMapper.ToActionResponse(existing));
        var subjectUserId = await GetSubjectUserIdAsync(report, cancellationToken);
        if (subjectUserId is null) return ApplicationResult<ModerationActionResponse>.Failure(NotFound("The reported target was not found."));
        var now = timeProvider.GetUtcNow();
        report.UpdateStatus(ContentReportStatus.DISMISSED, now);
        var action = new ModerationAction(report.Id, moderatorUserId, subjectUserId.Value, report.TargetType, report.TargetId,
            ModerationActionType.DISMISS_REPORT, reason ?? "No violation found.", internalNote, now);
        await repository.InsertAsync(action, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<ModerationActionResponse>.Success(AdminMapper.ToActionResponse(action));
    }

    public async Task<ApplicationResult<ModerationActionResponse>> RemoveReportedContentAsync(Guid moderatorUserId, Guid reportId,
        string? reason, string? internalNote, CancellationToken cancellationToken = default)
    {
        var report = await repository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null) return ApplicationResult<ModerationActionResponse>.Failure(NotFound("The report was not found."));
        if (report.TargetType != ReportTargetType.POST) return ApplicationResult<ModerationActionResponse>.Failure(Validation("Only reported posts can be removed in Moderation V1."));
        var post = await repository.FindPostAsync(report, cancellationToken);
        if (post is null) return ApplicationResult<ModerationActionResponse>.Failure(NotFound("The reported post was not found."));
        var now = timeProvider.GetUtcNow();
        if (post.DeletedAtUtc is null)
        {
            var removed = await postsService.DeletePostForModerationAsync(post.Id, cancellationToken);
            if (!removed.Succeeded) return ApplicationResult<ModerationActionResponse>.Failure(Validation(
                "The reported post could not be removed."));
        }
        report.UpdateStatus(ContentReportStatus.REVIEWED, now);
        var action = new ModerationAction(report.Id, moderatorUserId, post.AuthorUserId, report.TargetType, report.TargetId,
            ModerationActionType.REMOVE_POST, reason ?? "Content violated community rules.", internalNote, now);
        await repository.InsertAsync(action, cancellationToken: cancellationToken);
        var notification = await notificationService.QueueAsync(post.AuthorUserId, null, NotificationType.ACCOUNT_WARNING, null, null, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null) await notificationService.PublishAsync(notification, cancellationToken);
        return ApplicationResult<ModerationActionResponse>.Success(AdminMapper.ToActionResponse(action));
    }

    public async Task<ApplicationResult<ModerationActionResponse>> WarnReportedUserAsync(Guid moderatorUserId, Guid reportId,
        string? reason, string? internalNote, CancellationToken cancellationToken = default)
    {
        var report = await repository.FindReportForUpdateAsync(reportId, cancellationToken);
        if (report is null) return ApplicationResult<ModerationActionResponse>.Failure(NotFound("The report was not found."));
        var subjectUserId = await GetSubjectUserIdAsync(report, cancellationToken);
        return subjectUserId is null ? ApplicationResult<ModerationActionResponse>.Failure(NotFound("The reported target was not found.")) :
            await WarnUserAsync(moderatorUserId, subjectUserId.Value, report, reason, internalNote, cancellationToken);
    }

    public async Task<ApplicationResult<ModerationActionResponse>> WarnUserAsync(Guid moderatorUserId, Guid userId,
        string? reason, string? internalNote, CancellationToken cancellationToken = default) =>
        await WarnUserAsync(moderatorUserId, userId, null, reason, internalNote, cancellationToken);

    public async Task<ApplicationResult<ModerationActionResponse>> SuspendUserAsync(Guid moderatorUserId, Guid userId,
        string? reason, int? durationHours, DateTimeOffset? suspendedUntilUtc, string? internalNote, CancellationToken cancellationToken = default)
    {
        if (moderatorUserId == userId) return ApplicationResult<ModerationActionResponse>.Failure(Forbidden("Administrators cannot suspend themselves."));
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return ApplicationResult<ModerationActionResponse>.Failure(NotFound("The user was not found."));
        var now = timeProvider.GetUtcNow();
        var until = suspendedUntilUtc ?? now.AddHours(durationHours!.Value);
        var state = await GetOrCreateStateAsync(userId, now, cancellationToken);
        state.Suspend(until, now);
        var action = new ModerationAction(null, moderatorUserId, userId, ReportTargetType.USER, userId,
            ModerationActionType.SUSPEND_USER, reason ?? "Account temporarily suspended.", internalNote, now, until);
        await repository.InsertAsync(action, cancellationToken: cancellationToken);
        await RevokeAllSessionsAsync(userId, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<ModerationActionResponse>.Success(AdminMapper.ToActionResponse(action));
    }

    public async Task<ApplicationResult<ModerationActionResponse>> DisableUserAsync(Guid moderatorUserId, Guid userId,
        string? reason, string? internalNote, CancellationToken cancellationToken = default)
    {
        if (moderatorUserId == userId) return ApplicationResult<ModerationActionResponse>.Failure(Forbidden("Administrators cannot disable themselves."));
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null) return ApplicationResult<ModerationActionResponse>.Failure(NotFound("The user was not found."));
        var now = timeProvider.GetUtcNow();
        var state = await GetOrCreateStateAsync(userId, now, cancellationToken);
        state.Disable(now);
        var action = new ModerationAction(null, moderatorUserId, userId, ReportTargetType.USER, userId,
            ModerationActionType.DISABLE_USER, reason ?? "Account disabled.", internalNote, now);
        await repository.InsertAsync(action, cancellationToken: cancellationToken);
        await RevokeAllSessionsAsync(userId, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<ModerationActionResponse>.Success(AdminMapper.ToActionResponse(action));
    }

    public async Task<ApplicationResult<ModerationActionResponse>> UnsuspendUserAsync(Guid moderatorUserId, Guid userId,
        string? reason, string? internalNote, CancellationToken cancellationToken = default) =>
        await ReverseAccountActionAsync(moderatorUserId, userId, false, reason, internalNote, cancellationToken);

    public async Task<ApplicationResult<ModerationActionResponse>> EnableUserAsync(Guid moderatorUserId, Guid userId,
        string? reason, string? internalNote, CancellationToken cancellationToken = default) =>
        await ReverseAccountActionAsync(moderatorUserId, userId, true, reason, internalNote, cancellationToken);

    public async Task<ApplicationResult<UserModerationStateResponse>> GetStateAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var state = await repository.FindModerationStateAsync(userId, cancellationToken);
        return ApplicationResult<UserModerationStateResponse>.Success(AdminMapper.ToUserStateResponse(state ?? new UserModerationState(userId, timeProvider.GetUtcNow())));
    }

    public async Task<ApplicationResult<ModerationActionPageResponse>> GetHistoryAsync(Guid userId, string? cursorValue, int limit, CancellationToken cancellationToken = default)
        => ApplicationResult<ModerationActionPageResponse>.Success(
            await LoadHistoryAsync(repository.QueryUserModerationHistory(userId), cursorValue, limit, cancellationToken));

    internal static async Task<ModerationActionPageResponse> LoadHistoryAsync(
        IQueryable<ModerationAction> query, string? cursorValue, int limit, CancellationToken cancellationToken)
    {
        var cursor = TimestampCursor.DecodeOrNull(cursorValue);
        if (cursor is not null) query = query.Where(action => action.CreatedAtUtc < cursor.CreatedAtUtc || (action.CreatedAtUtc == cursor.CreatedAtUtc && action.Id.CompareTo(cursor.Id) < 0));
        var candidates = await query.OrderByDescending(action => action.CreatedAtUtc).ThenByDescending(action => action.Id).Take(limit + 1).ToListAsync(cancellationToken);
        var items = candidates.Take(limit).Select(AdminMapper.ToActionResponse).ToArray();
        return new(items, candidates.Count > limit ? new TimestampCursor(candidates[limit - 1].CreatedAtUtc, candidates[limit - 1].Id).Encode() : null);
    }

    private async Task<ApplicationResult<ModerationActionResponse>> WarnUserAsync(Guid moderatorUserId, Guid userId, ContentReport? report,
        string? reason, string? internalNote, CancellationToken cancellationToken)
    {
        if (await userManager.FindByIdAsync(userId.ToString()) is null) return ApplicationResult<ModerationActionResponse>.Failure(NotFound("The user was not found."));
        var now = timeProvider.GetUtcNow();
        var state = await GetOrCreateStateAsync(userId, now, cancellationToken);
        state.Warn(now);
        report?.UpdateStatus(ContentReportStatus.REVIEWED, now);
        var targetType = report?.TargetType ?? ReportTargetType.USER;
        var targetId = report?.TargetId ?? userId;
        var action = new ModerationAction(report?.Id, moderatorUserId, userId, targetType, targetId,
            ModerationActionType.WARN_USER, reason ?? "Account warning.", internalNote, now);
        await repository.InsertAsync(action, cancellationToken: cancellationToken);
        var notification = await notificationService.QueueAsync(userId, null, NotificationType.ACCOUNT_WARNING, null, null, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (notification is not null) await notificationService.PublishAsync(notification, cancellationToken);
        return ApplicationResult<ModerationActionResponse>.Success(AdminMapper.ToActionResponse(action));
    }

    private async Task<ApplicationResult<ModerationActionResponse>> ReverseAccountActionAsync(Guid moderatorUserId, Guid userId, bool enable,
        string? reason, string? internalNote, CancellationToken cancellationToken)
    {
        if (moderatorUserId == userId) return ApplicationResult<ModerationActionResponse>.Failure(Forbidden("Administrators cannot change their own moderation state."));
        if (await userManager.FindByIdAsync(userId.ToString()) is null) return ApplicationResult<ModerationActionResponse>.Failure(NotFound("The user was not found."));
        var now = timeProvider.GetUtcNow();
        var state = await GetOrCreateStateAsync(userId, now, cancellationToken);
        if (enable) state.Enable(now); else state.Unsuspend(now);
        var action = new ModerationAction(null, moderatorUserId, userId, ReportTargetType.USER, userId,
            enable ? ModerationActionType.ENABLE_USER : ModerationActionType.UNSUSPEND_USER,
            reason ?? (enable ? "Account enabled." : "Account suspension cleared."), internalNote, now);
        await repository.InsertAsync(action, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ApplicationResult<ModerationActionResponse>.Success(AdminMapper.ToActionResponse(action));
    }

    private async Task<UserModerationState> GetOrCreateStateAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var state = await repository.FindModerationStateForUpdateAsync(userId, cancellationToken);
        if (state is not null) return state;
        state = new UserModerationState(userId, now);
        repository.AddUserModerationState(state);
        return state;
    }

    private async Task<Guid?> GetSubjectUserIdAsync(ContentReport report, CancellationToken cancellationToken) => report.TargetType switch
    {
        ReportTargetType.USER => await repository.FindUserSubjectIdAsync(report, cancellationToken),
        ReportTargetType.POST => await repository.FindPostAuthorIdAsync(report, cancellationToken),
        ReportTargetType.PAGE or ReportTargetType.GROUP => (await GetCommunityTargetAsync(report, cancellationToken)).OwnerUserId,
        _ => null
    };

    private async Task<(Guid? OwnerUserId, string? Name)> GetCommunityTargetAsync(
        ContentReport report, CancellationToken cancellationToken)
    {
        var targets = await repository.LoadCommunityReportTargetsAsync(report.TargetType, [report.TargetId], cancellationToken);
        return targets.TryGetValue(report.TargetId, out var target) ? (target.OwnerUserId, target.Name) : (null, null);
    }

    private async Task<string?> GetTargetPreviewAsync(ContentReport report, CancellationToken cancellationToken)
    {
        if (report.TargetType == ReportTargetType.USER)
            return await repository.FindReportedUsernameAsync(report, cancellationToken);
        if (report.TargetType != ReportTargetType.POST) return null;
        var content = await repository.FindReportedPostContentAsync(report, cancellationToken);
        return content is { Length: > 160 } ? content[..160] : content;
    }

    private async Task RevokeAllSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await repository.RevokeUserSessionsAsync(userId, now, cancellationToken);
        await repository.RevokeUserRefreshTokensAsync(userId, now, cancellationToken);
    }

    private static ApplicationError Validation(string message) => new("moderation_validation_failed", message, ApplicationErrorType.VALIDATION);
    private static ApplicationError NotFound(string message) => new("moderation_target_not_found", message, ApplicationErrorType.NOT_FOUND);
    private static ApplicationError Forbidden(string message) => new("moderation_action_forbidden", message, ApplicationErrorType.FORBIDDEN);
}
