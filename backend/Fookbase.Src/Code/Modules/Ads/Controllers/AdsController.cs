using Fookbase.Api.Modules.Ads.DTOs.Requests;
using Fookbase.Api.Modules.Ads.Services;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Ads.Controllers;

[ApiController]
[Route("api/ads")]
[Authorize]
public sealed class AdsController(AdBannerService adBannerService, AdProposalService adProposalService) : ControllerBase
{
    [HttpGet("sidebar")]
    public async Task<IResult> GetSidebarAsync(CancellationToken cancellationToken)
    {
        var banner = await adBannerService.GetSidebarAsync(cancellationToken);
        return banner is null ? Results.NoContent() : Results.Ok(banner);
    }

    [HttpGet("proposals")]
    public async Task<IResult> GetMyProposalsAsync([FromQuery] AdProposalPageRequest page, CancellationToken cancellationToken) =>
        Results.Ok(await adProposalService.ListMineAsync(User.GetUserId(), page, cancellationToken));

    [HttpPost("proposals")]
    public async Task<IResult> SubmitProposalAsync(CreateAdProposalRequest request, CancellationToken cancellationToken)
    {
        var proposal = await adProposalService.SubmitAsync(User.GetUserId(), request, cancellationToken);
        return Results.Json(proposal, statusCode: StatusCodes.Status201Created);
    }

    [HttpPut("proposals/{id:guid}")]
    public async Task<IResult> UpdateProposalAsync(Guid id, CreateAdProposalRequest request,
        CancellationToken cancellationToken)
    {
        var proposal = await adProposalService.UpdateAsync(id, User.GetUserId(), request, cancellationToken);
        return Results.Ok(proposal);
    }
}
