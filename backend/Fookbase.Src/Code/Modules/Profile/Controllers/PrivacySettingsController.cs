using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Modules.Profile.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Profile.Controllers;

[ApiController]
[Authorize]
[Route("api/privacy")]
public sealed class PrivacySettingsController(UserPrivacySettingsService privacySettingsService) : ControllerBase
{
    [HttpGet]
    public async Task<IResult> GetAsync(CancellationToken cancellationToken) =>
        Results.Ok(
            await privacySettingsService.GetAsync(
                User.GetUserId(),
                cancellationToken));

    [HttpPatch]
    public async Task<IResult> UpdateAsync(
        UpdatePrivacySettingsRequest request,
        CancellationToken cancellationToken) =>
            Results.Ok(
                await privacySettingsService.UpdateAsync(
                    User.GetUserId(),
                    request,
                    cancellationToken));
}
