using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Modules.Profile.DTOs.Responses;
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
        Respond(page,
            await birthdayService.GetUpcomingBirthdaysAsync(
                User.GetUserId(),
                days: null,
                cancellationToken));

    [HttpGet("today")]
    public async Task<IResult> GetTodaysBirthdaysAsync([FromQuery] BirthdayPageRequest page, CancellationToken cancellationToken) =>
        Respond(page,
            await birthdayService.GetTodaysBirthdaysAsync(
                User.GetUserId(),
                cancellationToken));

    [HttpGet("upcoming")]
    public async Task<IResult> GetUpcomingBirthdaysAsync(
        [FromQuery] BirthdayPageRequest page,
        CancellationToken cancellationToken,
        [Range(1, 30, ErrorMessage = "Số ngày xem sinh nhật sắp tới phải từ {1} đến {2}.")]
        int days = 7) =>
        Respond(page,
            await birthdayService.GetUpcomingBirthdaysAsync(
                User.GetUserId(),
                days,
                cancellationToken));

    private static IResult Respond(BirthdayPageRequest page, IReadOnlyList<BirthdayFriendResponse> birthdays)
    {
        var search = page.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var normalized = NormalizeSearch(search);
            birthdays = birthdays.Where(item => NormalizeSearch(item.DisplayName).Contains(normalized, StringComparison.Ordinal))
                .ToList();
        }

        if (page.Limit is not { } limit)
        {
            return Results.Ok(birthdays);
        }

        return Results.Ok(new PagedResponse<BirthdayFriendResponse>(
            birthdays.Skip(page.Offset).Take(limit).ToList(), page.Offset, limit, birthdays.Count));
    }

    private static string NormalizeSearch(string text) =>
        new string(text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .ToArray());
}
