using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Modules.Profile.Services;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Profile.Controllers;

[ApiController]
[Route("api/user-profiles")]
public sealed class UserProfileController(UserProfileService profileService) : ControllerBase
{
    [HttpGet("{userId:guid}")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicProfiles)]
    [AllowAnonymous]
    public async Task<IResult> GetByIdAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        Results.Ok(
            await profileService.GetAsync(
                userId,
                User.GetUserIdOrNull(),
                cancellationToken));

    [HttpGet("me")]
    [Authorize]
    [OutputCache(PolicyName = RedisOutputCachePolicies.CurrentProfile)]
    public async Task<IResult> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        return Results.Ok(await profileService.GetAsync(userId, userId, cancellationToken));
    }

    [HttpPatch("me")]
    [Authorize]
    public async Task<IResult> UpdateCurrentAsync(
        UpdateUserProfileRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await profileService.UpdateAsync(User.GetUserId(), request, cancellationToken));

    [HttpPatch("me/avatar")]
    [Authorize]
    public async Task<IResult> UpdateAvatarAsync(
        UpdateUserProfileImageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await profileService.UpdateAvatarAsync(User.GetUserId(), request.MediaId, cancellationToken));

    [HttpPatch("me/cover")]
    [Authorize]
    public async Task<IResult> UpdateCoverAsync(
        UpdateUserProfileImageRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await profileService.UpdateCoverAsync(User.GetUserId(), request.MediaId, cancellationToken));
}
