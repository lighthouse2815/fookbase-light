using Fookbase.Api.Modules.Profile.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Mappers;
using Fookbase.Api.Modules.Profile.Repositories;

namespace Fookbase.Api.Modules.Profile.Services;

public sealed class BirthdayService(UserProfileRepository userProfileRepository)
{
    public async Task<IReadOnlyList<BirthdayFriendResponse>> GetTodaysBirthdaysAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);

        var candidates = await userProfileRepository.GetBirthdayCandidatesAsync(
            actorUserId,
            cancellationToken);

        return candidates
            .Where(candidate => EffectiveBirthday(candidate.DateOfBirth, today.Year) == today)
            .OrderBy(candidate => candidate.DisplayName)
            .ThenBy(candidate => candidate.UserId)
            .Select(UserProfileMapper.ToBirthdayFriendResponse)
            .ToList();
    }

    public async Task<IReadOnlyList<BirthdayFriendResponse>> GetUpcomingBirthdaysAsync(
        Guid actorUserId,
        int? days,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        DateOnly? end = days is int dayCount ? today.AddDays(dayCount) : null;

        var candidates = await userProfileRepository.GetBirthdayCandidatesAsync(
            actorUserId,
            cancellationToken);

        return candidates
            .Select(candidate => new { Candidate = candidate, Next = NextBirthday(candidate.DateOfBirth, today) })
            .Where(item => !end.HasValue || (item.Next > today && item.Next <= end.Value))
            .OrderBy(item => item.Next)
            .ThenBy(item => item.Candidate.DisplayName)
            .ThenBy(item => item.Candidate.UserId)
            .Select(item => UserProfileMapper.ToBirthdayFriendResponse(item.Candidate))
            .ToList();
    }

    private static DateOnly NextBirthday(DateOnly birthDate, DateOnly today)
    {
        var occurrence = EffectiveBirthday(birthDate, today.Year);
        return occurrence < today ? EffectiveBirthday(birthDate, today.Year + 1) : occurrence;
    }

    private static DateOnly EffectiveBirthday(DateOnly birthDate, int year) =>
        new(year, birthDate.Month, Math.Min(birthDate.Day, DateTime.DaysInMonth(year, birthDate.Month)));
}
