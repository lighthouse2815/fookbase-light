using Fookbase.Api.Modules.Ads.DTOs.Requests;
using Fookbase.Api.Modules.Ads.Services;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Shared.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Ads.Controllers;

[ApiController]
[Route("api/ads")]
[Authorize]
public sealed class AdsController(AdBannerService service, AdProposalService proposals) : ControllerBase
{
    [HttpGet("sidebar")]
    public async Task<IResult> GetSidebarAsync(CancellationToken cancellationToken)
    {
        var banner = await service.GetSidebarAsync(cancellationToken);
        return banner is null ? Results.NoContent() : Results.Ok(banner);
    }

    [HttpGet("proposals")]
    public async Task<IResult> GetMyProposalsAsync([FromQuery] AdProposalPageRequest page, CancellationToken cancellationToken) =>
        Results.Ok(await proposals.ListMineAsync(User.GetUserId(), page, cancellationToken));

    [HttpPost("proposals")]
    public async Task<IResult> SubmitProposalAsync([FromBody] CreateAdProposalRequest request, CancellationToken cancellationToken)
    {
        var result = await proposals.SubmitAsync(User.GetUserId(), request, cancellationToken);
        return result.Succeeded
            ? Results.Json(result.Value, statusCode: StatusCodes.Status201Created)
            : result.Error!.ToHttpResult();
    }

    [HttpPut("proposals/{id:guid}")]
    public async Task<IResult> UpdateProposalAsync(Guid id, [FromBody] CreateAdProposalRequest request,
        CancellationToken cancellationToken)
    {
        var result = await proposals.UpdateAsync(id, User.GetUserId(), request, cancellationToken);
        return result.Succeeded ? Results.Ok(result.Value) : result.Error!.ToHttpResult();
    }
}
