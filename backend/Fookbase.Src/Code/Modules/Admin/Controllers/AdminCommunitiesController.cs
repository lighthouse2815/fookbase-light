using Fookbase.Api.Modules.AdminAudit.Common;
using Fookbase.Api.Modules.Admin.Domain.Enums;
using Fookbase.Api.Modules.Admin.DTOs.Requests;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Modules.Admin.Services;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Shared.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Admin.Controllers;

[ApiController]
[Route("api/admin/communities/{kind:regex(^(page|group)$)}")]
[Authorize(Policy = AdminPolicy.Name)]
public sealed class AdminCommunitiesController(CommunityModerationService moderation) : ControllerBase
{
    [HttpGet]
    public Task<PagedResponse<AdminCommunityResponse>> GetAsync(
        string kind, [FromQuery] AdminCommunityPageRequest request, CancellationToken cancellationToken) =>
        moderation.GetCommunitiesAsync(TargetType(kind), request, cancellationToken);

    [HttpGet("{targetId:guid}/history")]
    public Task<ModerationActionPageResponse> GetHistoryAsync(
        string kind, Guid targetId, [FromQuery] ModerationHistoryRequest request, CancellationToken cancellationToken) =>
        moderation.GetHistoryAsync(TargetType(kind), targetId, request, cancellationToken);

    [HttpPatch("{targetId:guid}/restriction")]
    [AdminAudit]
    public async Task<IResult> SetRestrictionAsync(
        string kind, Guid targetId, UpdateCommunityRestrictionRequest request, CancellationToken cancellationToken)
    {
        var result = await moderation.SetRestrictionAsync(
            User.GetUserId(), TargetType(kind), targetId, request, cancellationToken);
        return result.Succeeded ? Results.Ok(result.Value) : result.Error!.ToHttpResult();
    }

    private static ReportTargetType TargetType(string kind) => Enum.Parse<ReportTargetType>(kind, ignoreCase: true);
}
