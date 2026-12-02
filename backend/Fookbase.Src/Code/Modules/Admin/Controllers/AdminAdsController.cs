using Fookbase.Api.Modules.AdminAudit.Common;
using Fookbase.Api.Modules.Ads.Domain.Enums;
using Fookbase.Api.Modules.Ads.DTOs.Requests;
using Fookbase.Api.Modules.Ads.Services;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Admin.Controllers;

[ApiController]
[Route("api/admin/ads")]
[Authorize(Policy = AdminPolicy.Name)]
public sealed class AdminAdsController(AdBannerService service, AdProposalService proposals) : ControllerBase
{
    [HttpGet("sidebar")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.AdminAdSettings)]
    public async Task<IResult> GetSidebarSettingsAsync(CancellationToken cancellationToken)
    {
        var settings = await service.GetSettingsAsync(cancellationToken);
        return settings is null ? Results.NoContent() : Results.Ok(settings);
    }

    [HttpPut("sidebar")]
    [AdminAudit]
    public async Task<IResult> UpdateSidebarAsync(
        [FromBody] UpdateAdBannerRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateSidebarAsync(User.GetUserId(), request, cancellationToken);
        return result.Succeeded ? Results.Ok(result.Value) : result.Error!.ToHttpResult();
    }

    [HttpGet("proposals")]
    public async Task<IResult> GetProposalsAsync([FromQuery] AdProposalStatus? status,
        [FromQuery] AdProposalPageRequest page, CancellationToken cancellationToken) =>
        Results.Ok(await proposals.ListForReviewAsync(status, page, cancellationToken));

    [HttpGet("proposals/{id:guid}/image")]
    public async Task<IResult> GetProposalImageAsync(Guid id, [FromQuery] string? contentVersion,
        CancellationToken cancellationToken)
    {
        var result = await proposals.GetPreviewAsync(id, cancellationToken, contentVersion);
        return result.Succeeded ? Results.Ok(result.Value) : result.Error!.ToHttpResult();
    }

    [HttpPost("proposals/{id:guid}/approve")]
    [AdminAudit]
    public async Task<IResult> ApproveProposalAsync(Guid id, [FromQuery] string? contentVersion,
        CancellationToken cancellationToken)
    {
        var result = await proposals.ApproveAsync(id, User.GetUserId(), cancellationToken, contentVersion);
        return result.Succeeded ? Results.Ok(result.Value) : result.Error!.ToHttpResult();
    }

    [HttpPost("proposals/{id:guid}/reject")]
    [AdminAudit]
    public async Task<IResult> RejectProposalAsync(Guid id, [FromBody] RejectAdProposalRequest request,
        [FromQuery] string? contentVersion, CancellationToken cancellationToken)
    {
        var result = await proposals.RejectAsync(id, User.GetUserId(), request, cancellationToken, contentVersion);
        return result.Succeeded ? Results.Ok(result.Value) : result.Error!.ToHttpResult();
    }

    [HttpPut("proposals/{id:guid}/publish")]
    [AdminAudit]
    public async Task<IResult> PublishProposalAsync(Guid id, [FromQuery] string? contentVersion,
        CancellationToken cancellationToken)
    {
        var result = await proposals.PublishAsync(id, User.GetUserId(), cancellationToken, contentVersion);
        return result.Succeeded ? Results.Ok(result.Value) : result.Error!.ToHttpResult();
    }
}
