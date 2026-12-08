using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Modules.Profile.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Entities;
using Fookbase.Api.Modules.Profile.Mappers;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Modules.Media.Services;
using Fookbase.Api.Modules.Photos.Domain.Enums;
using Fookbase.Api.Modules.Photos.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Posts.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Profile.Services;

public sealed class UserProfileService(
    UserProfileRepository userProfileRepository,
    MediaService mediaService,
    AlbumMediaService albumMediaService,
    PostsService postsService,
    UserPrivacySettingsService privacySettingsService,
    FookbaseUnitOfWork unitOfWork)
{
    public async Task EnsureCreatedAsync(
        Guid userId,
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
                    dateOfBirth,
                    gender,
                    DateTimeOffset.UtcNow,
                    displayName
                ),
                autoSave: true,
                cancellationToken: cancellationToken);
        }
    }

    internal async Task EnsureActiveProfileAsync(Guid userId, CancellationToken cancellationToken)
    {
        if (!await userProfileRepository.AnyAsync(
            profile => profile.UserId == userId && profile.User.IsActive,
            cancellationToken))
        {
            throw new BusinessException(ErrorCode.USER_NOT_FOUND);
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

        if (profile.IsBlocked) throw new BusinessException(ErrorCode.PROFILE_BLOCKED);

        if (!profile.IsActive) throw new BusinessException(ErrorCode.PROFILE_INACTIVE);

        return UserProfileMapper.ToProfileResponse(profile);
    }

    public async Task<UserProfileResponse> UpdateAsync(
        Guid userId,
        UpdateUserProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        var profile = await userProfileRepository.FindAsync(
            item => item.UserId == userId,
            includeDetails: false,
            cancellationToken: cancellationToken)
            ?? throw new BusinessException(ErrorCode.PROFILE_NOT_FOUND);

        profile.Update(
            request.DisplayName,
            request.Bio,
            request.DateOfBirth,
            request.CurrentCity,
            request.Hometown,
            request.Workplace,
            request.Education,
            request.Website,
            DateTimeOffset.UtcNow);

        await userProfileRepository.UpdateAsync(
            profile,
            autoSave: true,
            cancellationToken: cancellationToken);

        return await GetAsync(userId, userId, cancellationToken);
    }

    public Task<UserProfileResponse> UpdateAvatarAsync(
        Guid userId,
        UpdateUserProfileImageRequest request,
        CancellationToken cancellationToken = default) =>
        UpdateProfileImageAsync(userId, request.MediaId, isAvatar: true, cancellationToken);

    public Task<UserProfileResponse> UpdateCoverAsync(
        Guid userId,
        UpdateUserProfileImageRequest request,
        CancellationToken cancellationToken = default) =>
        UpdateProfileImageAsync(userId, request.MediaId, isAvatar: false, cancellationToken);

    private async Task<UserProfileResponse> UpdateProfileImageAsync(
        Guid userId,
        Guid mediaId,
        bool isAvatar,
        CancellationToken cancellationToken)
    {
        await using (var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken))
        {
            await mediaService.ValidateProfileImageForUpdateAsync(userId, mediaId, cancellationToken);

            var profile = await userProfileRepository.FindAsync(
                item => item.UserId == userId,
                includeDetails: false,
                cancellationToken: cancellationToken)
                ?? throw new BusinessException(ErrorCode.PROFILE_NOT_FOUND);

            var now = DateTimeOffset.UtcNow;
            var imageChanged = isAvatar ? profile.SetAvatar(mediaId, now) : profile.SetCover(mediaId, now);

            await userProfileRepository.UpdateAsync(
                profile,
                autoSave: true,
                cancellationToken: cancellationToken);

            await albumMediaService.AddSystemMediaAsync(
                userId,
                isAvatar ? PhotoAlbumType.PROFILE_PICTURES : PhotoAlbumType.COVER_PHOTOS,
                mediaId,
                cancellationToken);

            if (imageChanged)
            {
                await PublishProfileImageUpdateAsync(
                    userId,
                    isAvatar ? Post.AvatarUpdatedPostContent : Post.CoverUpdatedPostContent,
                    mediaId,
                    cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }

        return await GetAsync(userId, userId, cancellationToken);
    }

    private async Task PublishProfileImageUpdateAsync(
        Guid userId,
        string content,
        Guid mediaId,
        CancellationToken cancellationToken)
    {
        var privacy = await privacySettingsService.GetDefaultPostPrivacyAsync(
            userId,
            cancellationToken);

        await postsService.CreateImageUpdatePostAsync(
            userId,
            content,
            privacy,
            PostContainerType.PROFILE,
            userId,
            mediaId,
            cancellationToken);
    }
}
