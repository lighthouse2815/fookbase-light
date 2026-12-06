using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using Fookbase.Api.Modules.AdminAudit.Common;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Notifications.DTOs.Requests;
using Fookbase.Api.Modules.Notifications.DTOs.Responses;
using Fookbase.Api.Modules.Notifications.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Admin.Controllers;

[ApiController]
[Route("api/admin/announcements")]
[Authorize(Policy = AdminPolicy.Name)]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class AdminAnnouncementsController(SystemAnnouncementsService systemAnnouncementsService) : ControllerBase
{
    [HttpGet]
    public Task<SystemAnnouncementPageResponse> GetAsync(
        [FromQuery] SystemAnnouncementPageRequest request, CancellationToken cancellationToken) =>
        systemAnnouncementsService.ListAsync(request, cancellationToken);

    [HttpPut("{announcementId:guid}")]
    [AdminAudit]
    public async Task<IResult> PublishAsync(
        Guid announcementId, [FromBody] SystemAnnouncementRequest request, CancellationToken cancellationToken)
    {
        var response = await systemAnnouncementsService.PublishAsync(announcementId, User.GetUserId(),
            User.FindFirstValue(JwtRegisteredClaimNames.UniqueName), request, cancellationToken);
        return Results.Ok(response);
    }
}
