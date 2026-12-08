using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Profile.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fookbase.Api.Modules.Profile.Controllers;

[ApiController]
[Authorize]
[Route("api/birthdays")]
public sealed class BirthdaysController(BirthdayService birthdayService) : ControllerBase
{
    [HttpGet]
    public async Task<IResult> GetAllBirthdaysAsync([FromQuery] BirthdayPageRequest page, CancellationToken cancellationToken) =>
        Results.Ok(await birthdayService.GetUpcomingBirthdaysAsync(
            User.GetUserId(),
            page,
            days: null,
            cancellationToken));

    [HttpGet("today")]
    public async Task<IResult> GetTodaysBirthdaysAsync([FromQuery] BirthdayPageRequest page, CancellationToken cancellationToken) =>
        Results.Ok(await birthdayService.GetTodaysBirthdaysAsync(
            User.GetUserId(),
            page,
            cancellationToken));

    [HttpGet("upcoming")]
    public async Task<IResult> GetUpcomingBirthdaysAsync(
        [FromQuery] BirthdayPageRequest page,
        CancellationToken cancellationToken,
        [Range(1, 30, ErrorMessage = "Số ngày xem sinh nhật sắp tới phải từ {1} đến {2}.")]
        int days = 7) =>
        Results.Ok(await birthdayService.GetUpcomingBirthdaysAsync(
            User.GetUserId(),
            page,
            days,
            cancellationToken));
}
