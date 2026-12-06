using Fookbase.Api.Modules.AdminAudit.Common;
using Fookbase.Api.Modules.Admin.DTOs.Requests;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Services;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Admin.Controllers;

[ApiController]
[Route("api/admin")]
[Authorize(Policy = AdminPolicy.Name)]
public sealed class AdminController(
    AdministrationUseCase administrationUseCase,
    AdministrationService administrationService,
    ReportsService reportsService,
    ModerationService moderationService,
    CommunityModerationService communityModerationService) : ControllerBase
{
    [HttpGet("dashboard")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.AdminDashboard)]
    public async Task<AdminDashboardResponse> GetDashboardAsync(CancellationToken cancellationToken) =>
        await administrationUseCase.GetDashboardAsync(cancellationToken);

    [HttpGet("hashtags")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.AdminTopHashtags)]
    public async Task<IResult> GetTopHashtagsAsync(CancellationToken cancellationToken, int days = 7) =>
        Results.Ok(await administrationUseCase.GetTopHashtagsAsync(days, cancellationToken));

    [HttpGet("users")]
    public async Task<IResult> GetUsersAsync(
        [FromQuery] AdminUserPageRequest request,
        CancellationToken cancellationToken)
    {
        var response = await administrationService.SearchUsersAsync(request.Query, request.Offset, request.Limit, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPatch("users/{userId:guid}/status")]
    [AdminAudit]
    public async Task<IResult> UpdateUserStatusAsync(
        Guid userId,
        UpdateUserStatusRequest request,
        CancellationToken cancellationToken)
    {
        var response = await administrationService.UpdateUserStatusAsync(
            User.GetUserId(), userId, request.IsActive!.Value, cancellationToken);
        return Results.Ok(response);
    }

    [HttpGet("reports")]
    public async Task<IResult> GetReportsAsync(
        [FromQuery] AdminReportPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(request.Cursor) || !string.IsNullOrWhiteSpace(request.TargetType))
        {
            var queue = await moderationService.GetQueueAsync(request.Status, request.TargetType, request.Cursor, request.Limit, cancellationToken);
            return Results.Ok(queue);
        }

        var response = await reportsService.GetReportsAsync(request.Status, request.Offset, request.Limit, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPatch("reports/{reportId:guid}/status")]
    [AdminAudit]
    public async Task<IResult> UpdateReportStatusAsync(
        Guid reportId,
        UpdateReportStatusRequest request,
        CancellationToken cancellationToken)
    {
        var response = await reportsService.UpdateReportStatusAsync(reportId, request.Status, cancellationToken);
        return Results.Ok(response);
    }

    [HttpGet("reports/{reportId:guid}")]
    public async Task<IResult> GetReportAsync(Guid reportId, CancellationToken cancellationToken)
    {
        var response = await moderationService.GetReportAsync(reportId, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("reports/{reportId:guid}/dismiss")]
    [AdminAudit]
    public async Task<IResult> DismissReportAsync(
        Guid reportId,
        DismissReportRequest request,
        CancellationToken cancellationToken)
    {
        var response = await moderationService.DismissReportAsync(
            User.GetUserId(), reportId, request.Reason, request.InternalNote, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("reports/{reportId:guid}/remove-content")]
    [AdminAudit]
    public async Task<IResult> RemoveReportedContentAsync(
        Guid reportId,
        ModerationReasonRequest request,
        CancellationToken cancellationToken)
    {
        var response = await moderationService.RemoveReportedContentAsync(
            User.GetUserId(), reportId, request.Reason, request.InternalNote, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("reports/{reportId:guid}/warn-user")]
    [AdminAudit]
    public async Task<IResult> WarnReportedUserAsync(
        Guid reportId,
        ModerationReasonRequest request,
        CancellationToken cancellationToken)
    {
        var response = await moderationService.WarnReportedUserAsync(
            User.GetUserId(), reportId, request.Reason, request.InternalNote, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("reports/{reportId:guid}/restrict-community")]
    [AdminAudit]
    public async Task<IResult> RestrictReportedCommunityAsync(
        Guid reportId, ModerationReasonRequest request, CancellationToken cancellationToken)
    {
        var response = await communityModerationService.RestrictFromReportAsync(
            User.GetUserId(), reportId, request, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("reports/{reportId:guid}/suspend-user")]
    [AdminAudit]
    public async Task<IResult> SuspendReportedUserAsync(
        Guid reportId,
        SuspendUserRequest request,
        CancellationToken cancellationToken)
    {
        var action = await moderationService.SuspendReportedUserAsync(User.GetUserId(), reportId, request, cancellationToken);
        return Results.Ok(action);
    }

    [HttpGet("users/{userId:guid}/moderation-state")]
    public async Task<IResult> GetModerationStateAsync(Guid userId, CancellationToken cancellationToken)
    {
        var response = await moderationService.GetStateAsync(userId, cancellationToken);
        return Results.Ok(response);
    }

    [HttpGet("users/{userId:guid}/moderation-history")]
    public async Task<IResult> GetModerationHistoryAsync(
        Guid userId,
        [FromQuery] ModerationHistoryRequest request,
        CancellationToken cancellationToken)
    {
        var response = await moderationService.GetHistoryAsync(userId, request.Cursor, request.Limit, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("users/{userId:guid}/warn")]
    [AdminAudit]
    public async Task<IResult> WarnUserAsync(
        Guid userId,
        ModerationReasonRequest request,
        CancellationToken cancellationToken)
    {
        var response = await moderationService.WarnUserAsync(
            User.GetUserId(), userId, request.Reason, request.InternalNote, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("users/{userId:guid}/suspend")]
    [AdminAudit]
    public async Task<IResult> SuspendUserAsync(
        Guid userId,
        SuspendUserRequest request,
        CancellationToken cancellationToken)
    {
        var response = await moderationService.SuspendUserAsync(User.GetUserId(), userId,
            request.Reason, request.DurationHours, request.SuspendedUntilUtc, request.InternalNote, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("users/{userId:guid}/unsuspend")]
    [AdminAudit]
    public async Task<IResult> UnsuspendUserAsync(
        Guid userId,
        ModerationReasonRequest request,
        CancellationToken cancellationToken)
    {
        var response = await moderationService.UnsuspendUserAsync(
            User.GetUserId(), userId, request.Reason, request.InternalNote, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("users/{userId:guid}/disable")]
    [AdminAudit]
    public async Task<IResult> DisableUserAsync(
        Guid userId,
        ModerationReasonRequest request,
        CancellationToken cancellationToken)
    {
        var response = await moderationService.DisableUserAsync(
            User.GetUserId(), userId, request.Reason, request.InternalNote, cancellationToken);
        return Results.Ok(response);
    }

    [HttpPost("users/{userId:guid}/enable")]
    [AdminAudit]
    public async Task<IResult> EnableUserAsync(
        Guid userId,
        ModerationReasonRequest request,
        CancellationToken cancellationToken)
    {
        var response = await moderationService.EnableUserAsync(
            User.GetUserId(), userId, request.Reason, request.InternalNote, cancellationToken);
        return Results.Ok(response);
    }

    [HttpDelete("posts/{postId:guid}")]
    [AdminAudit]
    public async Task<IResult> DeletePostAsync(Guid postId, CancellationToken cancellationToken)
    {
        await administrationUseCase.DeletePostAsync(postId, cancellationToken);
        return Results.NoContent();
    }
}
