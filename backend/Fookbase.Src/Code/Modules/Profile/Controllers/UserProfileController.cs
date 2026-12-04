using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Modules.Profile.Services;
using Fookbase.Api.Shared.Caching;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;

namespace Fookbase.Api.Modules.Profile.Controllers;

[ApiController]
[Route(UserProfileRoutes.Prefix)]
[Route("api/users")] // Compatibility with older profile clients.
public sealed class UserProfileController(
    UserProfileService profileService,
    MediaReadService mediaRead,
    IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet("search")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicProfiles)]
    [AllowAnonymous]
    public async Task<IResult> SearchAsync(
        string? query,
        CancellationToken cancellationToken,
        int offset = 0,
        int limit = 20) =>
        Results.Ok(await profileService.SearchAsync(query, offset, limit, GetViewerUserId(), cancellationToken));

    [HttpGet("{userId:guid}")]
    [OutputCache(PolicyName = RedisOutputCachePolicies.PublicProfiles)]
    [AllowAnonymous]
    public async Task<IResult> GetByIdAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        Results.Ok(await profileService.GetAsync(userId, GetViewerUserId(), cancellationToken));

    [HttpGet("{userId:guid}/avatar")]
    [AllowAnonymous]
    public async Task<IResult> GetAvatarAsync(Guid userId, CancellationToken cancellationToken)
    {
        var media = await profileService.GetProfileMediaAsync(userId, cancellationToken);
        if (media is null)
        {
            return Results.NotFound();
        }

        var fileName = media.Gender switch
        {
            Gender.FEMALE => "avatar-female.jpeg",
            Gender.MALE => "avatar-male.jpeg",
            Gender.OTHER => "avatar-other.jpeg",
            _ => "avatar-prefer-not-to-say.jpeg"
        };

        return await GetProfileImageAsync(media.AvatarMediaId, fileName, "image/jpeg", cancellationToken);
    }

    [HttpGet("{userId:guid}/cover")]
    [AllowAnonymous]
    public async Task<IResult> GetCoverAsync(Guid userId, CancellationToken cancellationToken)
    {
        var media = await profileService.GetProfileMediaAsync(userId, cancellationToken);
        return media is null
            ? Results.NotFound()
            : await GetProfileImageAsync(media.CoverMediaId, "cover.gif", "image/gif", cancellationToken);
    }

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
        UpdateUserProfileRequest request,
        CancellationToken cancellationToken) =>
        Results.Ok(await profileService.UpdateAsync(User.GetUserId(), request, cancellationToken));

    private Guid? GetViewerUserId() =>
        Guid.TryParse(User.FindFirstValue(JwtRegisteredClaimNames.Sub), out var userId) ? userId : null;

    private async Task<IResult> GetProfileImageAsync(
        Guid? mediaId,
        string defaultFileName,
        string defaultContentType,
        CancellationToken cancellationToken)
    {
        if (mediaId is { } id)
        {
            var readUrl = await mediaRead.CreateReadUrlAsync(id, cancellationToken);
            if (readUrl.Succeeded)
            {
                return Results.Redirect(readUrl.Value!.Url);
            }
        }

        var file = environment.WebRootFileProvider.GetFileInfo($"profile-defaults/{defaultFileName}");
        return file.Exists ? Results.File(file.CreateReadStream(), defaultContentType) : Results.NotFound();
    }
}
