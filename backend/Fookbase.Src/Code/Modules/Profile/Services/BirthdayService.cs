using System.Globalization;
using System.Text;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Modules.Profile.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Mappers;
using Fookbase.Api.Modules.Profile.Repositories;

namespace Fookbase.Api.Modules.Profile.Services;

public sealed class BirthdayService(UserProfileRepository userProfileRepository)
{
    public async Task<object> GetTodaysBirthdaysAsync(
        Guid actorUserId,
        BirthdayPageRequest request,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        var candidates = await userProfileRepository.GetBirthdayCandidatesAsync(
            actorUserId,
            cancellationToken);

        var birthdays = candidates
            .Where(candidate => EffectiveBirthday(candidate.DateOfBirth, today.Year) == today)
            .OrderBy(candidate => candidate.DisplayName)
            .ThenBy(candidate => candidate.UserId)
            .Select(UserProfileMapper.ToBirthdayFriendResponse)
            .ToList();
        return FilterAndPage(request, birthdays);
    }

    public async Task<object> GetUpcomingBirthdaysAsync(
        Guid actorUserId,
        BirthdayPageRequest request,
        int? days,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        DateOnly? end = days is int dayCount ? today.AddDays(dayCount) : null;

        var candidates = await userProfileRepository.GetBirthdayCandidatesAsync(
            actorUserId,
            cancellationToken);

        var birthdays = candidates
            .Select(candidate => new { Candidate = candidate, Next = NextBirthday(candidate.DateOfBirth, today) })
            .Where(item => !end.HasValue || (item.Next > today && item.Next <= end.Value))
            .OrderBy(item => item.Next)
            .ThenBy(item => item.Candidate.DisplayName)
            .ThenBy(item => item.Candidate.UserId)
            .Select(item => UserProfileMapper.ToBirthdayFriendResponse(item.Candidate))
            .ToList();
        return FilterAndPage(request, birthdays);
    }

    private static object FilterAndPage(BirthdayPageRequest request, IReadOnlyList<BirthdayFriendResponse> birthdays)
    {
        var search = request.Search?.Trim();
        if (!string.IsNullOrEmpty(search))
        {
            var normalized = NormalizeSearch(search);
            birthdays = birthdays.Where(item => NormalizeSearch(item.DisplayName).Contains(normalized, StringComparison.Ordinal))
                .ToList();
        }

        return request.Limit is { } limit
            ? new PagedResponse<BirthdayFriendResponse>(birthdays.Skip(request.Offset).Take(limit).ToList(),
                request.Offset, limit, birthdays.Count)
            : birthdays;
    }

    private static string NormalizeSearch(string text) =>
        new(text.ToLowerInvariant().Replace('đ', 'd').Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            .ToArray());

    private static DateOnly NextBirthday(DateOnly birthDate, DateOnly today)
    {
        var occurrence = EffectiveBirthday(birthDate, today.Year);
        return occurrence < today ? EffectiveBirthday(birthDate, today.Year + 1) : occurrence;
    }

    private static DateOnly EffectiveBirthday(DateOnly birthDate, int year) =>
        new(year, birthDate.Month, Math.Min(birthDate.Day, DateTime.DaysInMonth(year, birthDate.Month)));
}
