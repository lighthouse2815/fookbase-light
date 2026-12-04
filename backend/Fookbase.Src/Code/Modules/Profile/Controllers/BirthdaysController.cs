using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Profile.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Profile.Controllers;

[ApiController]
[Authorize]
[Route("api/birthdays")]
public sealed class BirthdaysController(UserProfileService profileService) : ControllerBase
{
    [HttpGet("today")]
    public async Task<IResult> GetTodaysBirthdaysAsync(CancellationToken cancellationToken) =>
        Results.Ok(
            await profileService.GetTodaysBirthdaysAsync(
                User.GetUserId(),
                cancellationToken));

    [HttpGet("upcoming")]
    public async Task<IResult> GetUpcomingBirthdaysAsync(
        CancellationToken cancellationToken,
        [Range(1, 30, ErrorMessage = "Số ngày xem sinh nhật sắp tới phải từ {1} đến {2}.")]
        int days = 7) =>
        Results.Ok(
            await profileService.GetUpcomingBirthdaysAsync(
                User.GetUserId(),
                days,
                cancellationToken));
}
