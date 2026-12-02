using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Groups.Domain.Enums;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Pages.Domain.Enums;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Posts.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Repositories;

public sealed class AdminRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, ModerationAction>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<UserModerationState?> FindModerationStateAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.UserModerationStates.AsNoTracking().SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);

    internal Task<int> CountUsersAsync(CancellationToken cancellationToken) =>
        dbContext.Users.CountAsync(cancellationToken);

    internal Task<int> CountActiveUsersAsync(CancellationToken cancellationToken) =>
        dbContext.Users.CountAsync(user => user.IsActive, cancellationToken);

    internal Task<Dictionary<Guid, UserModerationState>> LoadModerationStatesAsync(
        Guid[] userIds,
        CancellationToken cancellationToken) =>
        dbContext.UserModerationStates.AsNoTracking().Where(state => userIds.Contains(state.UserId))
            .ToDictionaryAsync(state => state.UserId, cancellationToken);

    internal IQueryable<User> QueryUsers() =>
        dbContext.Users.AsNoTracking();

    internal IQueryable<IdentityUserRole<Guid>> QueryUserRoles() =>
        dbContext.UserRoles.AsNoTracking();

    internal IQueryable<IdentityRole<Guid>> QueryRoles() =>
        dbContext.Roles.AsNoTracking();

    internal Task<Dictionary<DateTime, int>> LoadUsersByDayAsync(
        DateTimeOffset start,
        DateTimeOffset end,
        CancellationToken cancellationToken) =>
        dbContext.Users
            .Where(user => user.CreatedAt >= start && user.CreatedAt < end)
            .GroupBy(user => user.CreatedAt.DateTime.Date)
            .Select(group => new { Date = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Date, item => item.Count, cancellationToken);

    internal Task<Dictionary<DateTime, int>> LoadPostsByDayAsync(
        DateTimeOffset start,
        DateTimeOffset end,
        CancellationToken cancellationToken) =>
        dbContext.Posts
            .Where(post => post.CreatedAtUtc >= start && post.CreatedAtUtc < end && post.DeletedAtUtc == null)
            .GroupBy(post => post.CreatedAtUtc.DateTime.Date)
            .Select(group => new { Date = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Date, item => item.Count, cancellationToken);

    internal Task<Dictionary<DateTime, int>> LoadReportsByDayAsync(
        DateTimeOffset start,
        DateTimeOffset end,
        CancellationToken cancellationToken) =>
        dbContext.ContentReports
            .Where(report => report.CreatedAtUtc >= start && report.CreatedAtUtc < end)
            .GroupBy(report => report.CreatedAtUtc.DateTime.Date)
            .Select(group => new { Date = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Date, item => item.Count, cancellationToken);

    internal Task<Dictionary<ContentReportStatus, int>> LoadReportsByStatusAsync(CancellationToken cancellationToken) =>
        dbContext.ContentReports
            .GroupBy(report => report.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);

    internal Task<ContentReport?> FindReportAsync(Guid reportId, CancellationToken cancellationToken) =>
        dbContext.ContentReports.AsNoTracking().SingleOrDefaultAsync(item => item.Id == reportId, cancellationToken);

    internal IQueryable<ModerationAction> QueryActionsForReport(ContentReport report, Guid? subjectUserId)
    {
        var actions = report.TargetType is ReportTargetType.PAGE or ReportTargetType.GROUP
            ? QueryTargetModerationHistory(report.TargetType, report.TargetId)
            : dbContext.ModerationActions.AsNoTracking().Where(action =>
                action.ReportId == report.Id || (subjectUserId != null && action.SubjectUserId == subjectUserId));
        return actions.OrderByDescending(action => action.CreatedAtUtc).ThenByDescending(action => action.Id).Take(20);
    }

    internal Task<int> CountTargetReportsAsync(ContentReport report, CancellationToken cancellationToken) =>
        dbContext.ContentReports.CountAsync(item => item.TargetType == report.TargetType && item.TargetId == report.TargetId, cancellationToken);

    internal Task<Dictionary<(ReportTargetType TargetType, Guid TargetId), int>> LoadReportCountsAsync(
        ContentReport[] page,
        CancellationToken cancellationToken) =>
        dbContext.ContentReports.AsNoTracking()
            .Where(item => page.Select(report => report.TargetId).Contains(item.TargetId))
            .GroupBy(item => new { item.TargetType, item.TargetId }).Select(group => new { group.Key.TargetType, group.Key.TargetId, Count = group.Count() })
            .ToDictionaryAsync(item => (item.TargetType, item.TargetId), item => item.Count, cancellationToken);

    internal Task<Dictionary<Guid, string?>> LoadUsersAsync(Guid[] userIds, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().Where(user => userIds.Contains(user.Id))
            .Select(user => new { user.Id, user.UserName }).ToDictionaryAsync(user => user.Id, user => user.UserName, cancellationToken);

    internal Task<Dictionary<Guid, (Guid AuthorUserId, string Content)>> LoadPostsAsync(
        Guid[] postIds,
        CancellationToken cancellationToken) =>
        dbContext.Posts.AsNoTracking().Where(post => postIds.Contains(post.Id))
            .Select(post => new { post.Id, post.AuthorUserId, post.Content }).ToDictionaryAsync(post => post.Id, post => (post.AuthorUserId, post.Content), cancellationToken);

    internal Task<ContentReport?> FindReportForUpdateAsync(Guid reportId, CancellationToken cancellationToken) =>
        dbContext.ContentReports.SingleOrDefaultAsync(item => item.Id == reportId, cancellationToken);

    internal Task<ModerationAction?> FindDismissActionAsync(Guid reportId, CancellationToken cancellationToken) =>
        dbContext.ModerationActions.AsNoTracking().Where(action => action.ReportId == reportId && action.ActionType == ModerationActionType.DISMISS_REPORT)
            .OrderByDescending(action => action.CreatedAtUtc).FirstOrDefaultAsync(cancellationToken);

    internal Task<Post?> FindPostAsync(ContentReport report, CancellationToken cancellationToken) =>
        dbContext.Posts.SingleOrDefaultAsync(item => item.Id == report.TargetId, cancellationToken);

    internal IQueryable<ModerationAction> QueryUserModerationHistory(Guid userId) =>
        dbContext.ModerationActions.AsNoTracking().Where(action => action.SubjectUserId == userId);

    internal Task<UserModerationState?> FindModerationStateForUpdateAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.UserModerationStates.SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);

    internal Task<Guid?> FindUserSubjectIdAsync(ContentReport report, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().Where(user => user.Id == report.TargetId).Select(user => (Guid?)user.Id).SingleOrDefaultAsync(cancellationToken);

    internal Task<Guid?> FindPostAuthorIdAsync(ContentReport report, CancellationToken cancellationToken) =>
        dbContext.Posts.AsNoTracking().Where(post => post.Id == report.TargetId).Select(post => (Guid?)post.AuthorUserId).SingleOrDefaultAsync(cancellationToken);

    internal Task<string?> FindReportedUsernameAsync(ContentReport report, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().Where(user => user.Id == report.TargetId).Select(user => user.UserName).SingleOrDefaultAsync(cancellationToken);

    internal Task<string?> FindReportedPostContentAsync(ContentReport report, CancellationToken cancellationToken) =>
        dbContext.Posts.AsNoTracking().Where(post => post.Id == report.TargetId).Select(post => post.Content).SingleOrDefaultAsync(cancellationToken);

    internal Task<int> RevokeUserSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.AuthSessions.Where(session => session.UserId == userId && session.RevokedAtUtc == null && session.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.RevokedAtUtc, now), cancellationToken);

    internal Task<int> RevokeUserRefreshTokensAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.Where(token => token.UserId == userId && token.RevokedAt == null && token.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);

    internal IQueryable<ContentReport> QueryContentReports() =>
        dbContext.ContentReports.AsNoTracking();

    private IQueryable<Page> AdminPages() =>
        dbContext.Pages.IgnoreQueryFilters([FookbaseDbContext.CommunityModerationFilter]);

    private IQueryable<Group> AdminGroups() =>
        dbContext.Groups.IgnoreQueryFilters([FookbaseDbContext.CommunityModerationFilter]);

    internal IQueryable<AdminCommunityResponse> QueryCommunities(ReportTargetType targetType) =>
        targetType == ReportTargetType.PAGE
            ? AdminPages().AsNoTracking().Where(page => page.DeletedAtUtc == null)
                .Select(page => new AdminCommunityResponse
                {
                    Id = page.Id,
                    Name = page.Name,
                    Username = page.Username,
                    OwnerUserId = page.Members.Where(member => member.Role == PageRole.OWNER)
                        .Select(member => (Guid?)member.UserId).FirstOrDefault() ?? page.CreatedByUserId,
                    OwnerUsername = page.Members.Where(member => member.Role == PageRole.OWNER)
                        .Select(member => member.User.UserName).FirstOrDefault() ?? page.CreatedByUser.UserName,
                    AudienceCount = page.Followers.Count,
                    IsPublic = page.Status == PageStatus.PUBLISHED,
                    ModerationRestrictedAtUtc = page.ModerationRestrictedAtUtc
                })
            : AdminGroups().AsNoTracking().Where(group => group.DeletedAtUtc == null)
                .Select(group => new AdminCommunityResponse
                {
                    Id = group.Id,
                    Name = group.Name,
                    Username = null,
                    OwnerUserId = group.OwnerUserId,
                    OwnerUsername = group.OwnerUser.UserName,
                    AudienceCount = group.Members.Count,
                    IsPublic = group.Privacy == GroupPrivacy.PUBLIC,
                    ModerationRestrictedAtUtc = group.ModerationRestrictedAtUtc
                });

    internal Task<Page?> FindPageForModerationAsync(Guid id, CancellationToken cancellationToken) =>
        AdminPages().Include(page => page.Members.Where(member => member.Role == PageRole.OWNER))
            .SingleOrDefaultAsync(page => page.Id == id && page.DeletedAtUtc == null, cancellationToken);

    internal Task<Group?> FindGroupForModerationAsync(Guid id, CancellationToken cancellationToken) =>
        AdminGroups().SingleOrDefaultAsync(group => group.Id == id && group.DeletedAtUtc == null, cancellationToken);

    internal Task<Dictionary<Guid, (Guid OwnerUserId, string Name)>> LoadCommunityReportTargetsAsync(
        ReportTargetType targetType, Guid[] ids, CancellationToken cancellationToken) =>
        targetType == ReportTargetType.PAGE
            ? AdminPages().AsNoTracking().Where(page => ids.Contains(page.Id))
                .Select(page => new {
                    page.Id, page.Name, OwnerUserId = page.Members.Where(member => member.Role == PageRole.OWNER)
                        .Select(member => (Guid?)member.UserId).FirstOrDefault() ?? page.CreatedByUserId
                })
                .ToDictionaryAsync(page => page.Id, page => (page.OwnerUserId, page.Name), cancellationToken)
            : AdminGroups().AsNoTracking().Where(group => ids.Contains(group.Id))
                .Select(group => new { group.Id, group.OwnerUserId, group.Name })
                .ToDictionaryAsync(group => group.Id, group => (group.OwnerUserId, group.Name), cancellationToken);

    internal IQueryable<ModerationAction> QueryTargetModerationHistory(ReportTargetType targetType, Guid targetId) =>
        dbContext.ModerationActions.AsNoTracking()
            .Where(action => action.TargetType == targetType && action.TargetId == targetId);

    internal void AddUserModerationState(UserModerationState item) =>
        dbContext.UserModerationStates.Add(item);
}
