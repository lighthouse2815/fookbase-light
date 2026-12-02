using Fookbase.Api.Modules.Users.Common;
using Fookbase.Api.Modules.Users.Domain.Enums;
using Fookbase.Api.Modules.Users.DTOs.Requests;
using Fookbase.Api.Modules.Users.DTOs.Responses;
using Fookbase.Api.Modules.Users.Entities;
using Fookbase.Api.Modules.Users.Mappers;
using Fookbase.Api.Modules.Users.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Services;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Users.Services;

public sealed class UserProfileService(
    UserProfileRepository userProfileRepository,
    MediaService mediaService,
    PhotosService photosService,
    PostsService postsService,
    PostMetadataService postMetadataService,
    UserPrivacySettingsService privacySettingsService)
{

    public async Task EnsureCreatedAsync(
        Guid userId,
        string username,
        DateOnly dateOfBirth,
        Gender gender,
        string? displayName = null,
        CancellationToken cancellationToken = default)
    {
        var hasUserProfile = await userProfileRepository.AnyAsync(
            profile => profile.UserId == userId,
            cancellationToken);

        if (!hasUserProfile)
        {
            await userProfileRepository.InsertAsync(
                new UserProfile(
                    userId,
                    username,
                    dateOfBirth,
                    gender,
                    DateTimeOffset.UtcNow,
                    displayName
                ),
                autoSave: true,
                cancellationToken: cancellationToken);
        }
    }

    public async Task<UserProfileResponse> GetAsync(
        Guid userId,
        Guid? viewerUserId = null,
        CancellationToken cancellationToken = default)
    {
        var profile = await userProfileRepository.GetProfileAsync(
            userId,
            viewerUserId,
            cancellationToken)
        ?? throw new BusinessException(ErrorCode.PROFILE_NOT_FOUND);

        return UsersMapper.ToProfileResponse(profile, viewerUserId);
    }

    public async Task<PagedResponse<UserProfileResponse>> SearchAsync(
        string? query,
        int offset,
        int limit,
        Guid? viewerUserId = null,
        CancellationToken cancellationToken = default)
    {
        if (offset < 0 || limit is < 1 or > 25)
        {
            throw new BusinessException(ErrorCode.INVALID_PROFILE_SEARCH_PAGINATION);
        }

        var normalizedQuery = query?.Trim().ToLowerInvariant();
        var (profiles, total) = await userProfileRepository.SearchProfilesAsync(
            normalizedQuery,
            offset,
            limit,
            viewerUserId,
            cancellationToken);

        var items = profiles.Select(
            profile => UsersMapper.ToProfileResponse(profile, viewerUserId)).ToList();

        return new PagedResponse<UserProfileResponse>(
            items,
            offset,
            limit,
            total);
    }

    public async Task<UserProfileResponse> UpdateAsync(
        Guid userId,
        UpdateUserProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.DateOfBirth > DateOnly.FromDateTime(DateTime.Today))
        {
            throw new BusinessException(ErrorCode.PROFILE_BIRTH_DATE_IN_FUTURE);
        }

        if (request.AvatarMediaId is { } avatarMediaId)
        {
            await mediaService.ValidateProfileImageAsync(userId, avatarMediaId, cancellationToken);
        }

        if (request.CoverMediaId is { } coverMediaId)
        {
            await mediaService.ValidateProfileImageAsync(userId, coverMediaId, cancellationToken);
        }

        var profile = await userProfileRepository.GetProfileForUpdateAsync(userId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.PROFILE_NOT_FOUND);

        await userProfileRepository.ExecuteInTransactionAsync(async () =>
        {
            var now = DateTimeOffset.UtcNow;
            if (request.BirthdayVisibility is { } birthdayVisibility)
            {
                var settings = await privacySettingsService.EnsureCreatedAsync(userId, cancellationToken);
                settings.Update(now, birthdayVisibility: birthdayVisibility);
            }

            var avatarChanged = request.AvatarMediaId is { } requestedAvatarMediaId &&
                requestedAvatarMediaId != profile.AvatarMediaId;
            var coverChanged = request.CoverMediaId is { } requestedCoverMediaId &&
                requestedCoverMediaId != profile.CoverMediaId;
            profile.Update(
                request.DisplayName,
                request.Bio,
                request.DateOfBirth,
                request.CurrentCity,
                request.AvatarMediaId,
                request.CoverMediaId,
                request.Hometown,
                request.Workplace,
                request.Education,
                request.Website,
                now);
            await userProfileRepository.SaveProfileChangesAsync(cancellationToken);
            if (request.AvatarMediaId is not null)
            {
                await photosService.AddSystemMediaAsync(userId, PhotoAlbumType.PROFILE_PICTURES, request.AvatarMediaId.Value, cancellationToken);
            }
            if (request.CoverMediaId is not null)
            {
                await photosService.AddSystemMediaAsync(userId, PhotoAlbumType.COVER_PHOTOS, request.CoverMediaId.Value, cancellationToken);
            }
            if (avatarChanged)
            {
                await CreateProfileMediaPostAsync(
                    userId, "đã cập nhật ảnh đại diện.", request.AvatarMediaId!.Value, cancellationToken);
            }
            if (coverChanged)
            {
                await CreateProfileMediaPostAsync(
                    userId, Post.CoverUpdatedPostContent, request.CoverMediaId!.Value, cancellationToken);
            }
        }, cancellationToken);

        return await GetAsync(userId, userId, cancellationToken);
    }

    private async Task CreateProfileMediaPostAsync(
        Guid userId,
        string content,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        var privacy = await privacySettingsService.GetDefaultPostPrivacyAsync(
            userId,
            cancellationToken);

        var created = await postsService.CreatePostCoreAsync(
            userId,
            content,
            privacy,
            [mediaId],
            cancellationToken,
            addToTimelinePhotos: false);

        await postMetadataService.SynchronizeAsync(
            created.Value!.Id,
            userId,
            cancellationToken);
    }

    public Task<Guid?> GetAvatarMediaIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        userProfileRepository.GetAvatarMediaIdAsync(userId, cancellationToken);

    public Task<Guid?> GetCoverMediaIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default) =>
        userProfileRepository.GetCoverMediaIdAsync(userId, cancellationToken);

    public async Task<IReadOnlyList<BirthdayFriendResponse>> GetTodaysBirthdaysAsync(
        Guid actorUserId,
        CancellationToken cancellationToken = default)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var candidates = await userProfileRepository.GetBirthdayCandidatesAsync(actorUserId, cancellationToken);
        return candidates.Where(candidate => EffectiveBirthday(candidate.DateOfBirth, today.Year) == today)
            .OrderBy(candidate => candidate.DisplayName).Select(ToBirthdayResponse).ToList();
    }

    public async Task<IReadOnlyList<BirthdayFriendResponse>> GetUpcomingBirthdaysAsync(
        Guid actorUserId,
        int days,
        CancellationToken cancellationToken = default)
    {
        if (days is < 1 or > 30)
        {
            throw new BusinessException(ErrorCode.INVALID_BIRTHDAY_DAYS);
        }

        var today = DateOnly.FromDateTime(DateTime.Today);
        var end = today.AddDays(days);
        var candidates = await userProfileRepository.GetBirthdayCandidatesAsync(actorUserId, cancellationToken);
        return candidates.Select(candidate => new { Candidate = candidate, Next = NextBirthday(candidate.DateOfBirth, today) })
            .Where(item => item.Next > today && item.Next <= end).OrderBy(item => item.Next)
            .ThenBy(item => item.Candidate.DisplayName).Select(item => ToBirthdayResponse(item.Candidate)).ToList();
    }

    private static BirthdayFriendResponse ToBirthdayResponse(UserProfileRepository.BirthdayCandidate candidate) =>
        UsersMapper.ToBirthdayFriendResponse(
            candidate,
            PublicProfileHandle.From(candidate.Username),
            UserProfileRoutes.AvatarUrl(candidate.UserId, candidate.AvatarMediaId));

    private static DateOnly NextBirthday(DateOnly birthDate, DateOnly today)
    {
        var occurrence = EffectiveBirthday(birthDate, today.Year);
        return occurrence < today ? EffectiveBirthday(birthDate, today.Year + 1) : occurrence;
    }

    private static DateOnly EffectiveBirthday(DateOnly birthDate, int year) =>
        new(year, birthDate.Month, Math.Min(birthDate.Day, DateTime.DaysInMonth(year, birthDate.Month)));
}
