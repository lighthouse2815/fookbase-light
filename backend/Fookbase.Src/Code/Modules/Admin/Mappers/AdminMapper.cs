using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Users.Common;
using Fookbase.Api.Shared.Common;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Admin.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class AdminMapper
{
    internal static AdminUserResponse ToUserResponse(
        User user, IReadOnlyList<string> roles, Guid? avatarMediaId, UserModerationState? state = null) =>
        MapUser(user, user.Email!, user.UserName!, roles, state?.WarningCount ?? 0, state?.SuspendedUntilUtc,
            state?.DisabledAtUtc, UserProfileRoutes.AvatarUrl(user.Id, avatarMediaId));

    private static partial AdminUserResponse MapUser(
        User user, string email, string username, IReadOnlyList<string> roles, int warningCount,
        DateTimeOffset? suspendedUntilUtc, DateTimeOffset? moderationDisabledAtUtc, string? avatarUrl);

    internal static partial ContentReportResponse ToReportResponse(ContentReport report);

    internal static partial ModerationReportResponse ToModerationReportResponse(ContentReport report);

    internal static partial ReportDetailResponse ToReportDetailResponse(
        ContentReport report, string? targetPreview, Guid? subjectUserId,
        IReadOnlyList<ModerationActionResponse> recentActions, int reportCount);

    internal static partial ModerationQueueReportResponse ToQueueReportResponse(
        ContentReport report, string? targetPreview, Guid? subjectUserId, int reportCount);

    internal static partial ModerationActionResponse ToActionResponse(ModerationAction action);

    internal static partial UserModerationStateResponse ToUserStateResponse(UserModerationState state);

    private static string MapTargetType(ReportTargetType value) => value.ToString().ToLowerInvariant();

    private static string MapReportStatus(ContentReportStatus value) => value.ToString().ToLowerInvariant();

    private static string MapReportReason(ReportReason value) => value.ToApiName().ToLowerInvariant();

    private static string MapActionType(ModerationActionType value) => value.ToApiName();
}
