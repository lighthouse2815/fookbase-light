using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Users.Common;
using Fookbase.Api.Modules.Users.DTOs.Requests;
using Fookbase.Api.Modules.Users.Services;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Users.Controllers;

[ApiController]
[Route(UserProfileRoutes.Prefix)]
[Route("api/users")] // Compatibility with older profile clients.
public sealed class UserProfileController(
    UserProfileService profileService,
    MediaReadService mediaRead) : ControllerBase
{
    [HttpGet("search")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicProfiles)]
    [AllowAnonymous]
    public async Task<IResult> SearchAsync(
        [FromQuery] string? query,
        CancellationToken cancellationToken,
        [FromQuery] int offset = 0,
        [FromQuery] int limit = 20) =>
        Results.Ok(await profileService.SearchAsync(query, offset, limit, GetViewerUserId(), cancellationToken));

    [HttpGet("{userId:guid}")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicProfiles)]
    [AllowAnonymous]
    public async Task<IResult> GetByIdAsync(
        [FromRoute] Guid userId,
        CancellationToken cancellationToken) =>
        Results.Ok(await profileService.GetAsync(userId, GetViewerUserId(), cancellationToken));

    [HttpGet("{userId:guid}/avatar")]
    [AllowAnonymous]
    public Task<IResult> GetAvatarAsync(
        [FromRoute] Guid userId,
        CancellationToken cancellationToken) =>
        GetProfileMediaAsync(
            () => profileService.GetAvatarMediaIdAsync(userId, cancellationToken), cancellationToken);

    [HttpGet("{userId:guid}/cover")]
    [AllowAnonymous]
    public Task<IResult> GetCoverAsync(
        [FromRoute] Guid userId,
        CancellationToken cancellationToken) =>
        GetProfileMediaAsync(
            () => profileService.GetCoverMediaIdAsync(userId, cancellationToken), cancellationToken);

    [HttpGet("me")]
    [Authorize]
    public async Task<IResult> GetCurrentAsync(CancellationToken cancellationToken)
    {
        var userId = User.GetUserId();
        return Results.Ok(await profileService.GetAsync(userId, userId, cancellationToken));
    }

    [HttpPatch("me")]
    [Authorize]
    public async Task<IResult> UpdateCurrentAsync(
        [FromBody] UpdateUserProfileRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await profileService.UpdateAsync(User.GetUserId(), request, cancellationToken));

    private Guid? GetViewerUserId() =>
        Guid.TryParse(User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId) ? userId : null;

    private async Task<IResult> GetProfileMediaAsync(
        Func<Task<Guid?>> getMediaId,
        CancellationToken cancellationToken)
    {
        var mediaId = await getMediaId();
        if (mediaId is null)
        {
            return Results.NotFound();
        }

        var readUrl = await mediaRead.CreateReadUrlAsync(mediaId.Value, cancellationToken);
        return readUrl.Succeeded ? Results.Redirect(readUrl.Value!.Url) : Results.NotFound();
    }
}
