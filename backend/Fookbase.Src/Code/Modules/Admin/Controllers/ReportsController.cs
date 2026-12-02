using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Admin.DTOs.Requests;
using Fookbase.Api.Modules.Admin.Services;
using Fookbase.Api.Shared.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Admin.Controllers;

[ApiController]
[Authorize]
[Route("api/reports")]
public sealed class ReportsController(ReportsService reportsService) : ControllerBase
{
    [HttpPost("users/{userId:guid}")]
    public async Task<IResult> ReportUserAsync(
        [FromRoute] Guid userId,
        [FromBody] CreateReportRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();
        var result = await reportsService.ReportUserAsync(actorUserId, userId, request, cancellationToken);
        return result.Succeeded
            ? Results.Created($"/api/reports/{result.Value!.Id}", result.Value)
            : result.Error!.ToHttpResult();
    }

    [HttpPost("posts/{postId:guid}")]
    public async Task<IResult> ReportPostAsync(
        [FromRoute] Guid postId,
        [FromBody] CreateReportRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = User.GetUserId();
        var result = await reportsService.ReportPostAsync(actorUserId, postId, request, cancellationToken);
        return result.Succeeded
            ? Results.Created($"/api/reports/{result.Value!.Id}", result.Value)
            : result.Error!.ToHttpResult();
    }

    [HttpPost("pages/{pageId:guid}")]
    public async Task<IResult> ReportPageAsync(
        Guid pageId, CreateReportRequest request, CancellationToken cancellationToken)
    {
        var result = await reportsService.ReportPageAsync(User.GetUserId(), pageId, request, cancellationToken);
        return result.Succeeded
            ? Results.Created($"/api/reports/{result.Value!.Id}", result.Value)
            : result.Error!.ToHttpResult();
    }

    [HttpPost("groups/{groupId:guid}")]
    public async Task<IResult> ReportGroupAsync(
        Guid groupId, CreateReportRequest request, CancellationToken cancellationToken)
    {
        var result = await reportsService.ReportGroupAsync(User.GetUserId(), groupId, request, cancellationToken);
        return result.Succeeded
            ? Results.Created($"/api/reports/{result.Value!.Id}", result.Value)
            : result.Error!.ToHttpResult();
    }
}
