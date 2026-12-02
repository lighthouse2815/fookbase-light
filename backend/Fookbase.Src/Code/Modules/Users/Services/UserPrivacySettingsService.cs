using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Users.DTOs.Requests;
using Fookbase.Api.Modules.Users.DTOs.Responses;
using Fookbase.Api.Modules.Users.Entities;
using Fookbase.Api.Modules.Users.Mappers;
using Fookbase.Api.Modules.Users.Repositories;

namespace Fookbase.Api.Modules.Users.Services;

public sealed class UserPrivacySettingsService(
    UserPrivacySettingsRepository userPrivacySettingsRepository)
{
    public async Task<UserPrivacySettings> EnsureCreatedAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var settings = await userPrivacySettingsRepository.FindAsync(
            item => item.UserId == userId,
            includeDetails: false,
            cancellationToken: cancellationToken);

        if (settings is not null)
        {
            return settings;
        }

        return await userPrivacySettingsRepository.InsertAsync(
            new UserPrivacySettings(userId, DateTimeOffset.UtcNow),
            autoSave: true,
            cancellationToken: cancellationToken);
    }

    public async Task<UserPrivacySettingsResponse> GetAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
            =>  UsersMapper.ToPrivacySettingsResponse(
                    await EnsureCreatedAsync(userId, cancellationToken)
                );

    public async Task<UserPrivacySettingsResponse> UpdateAsync(
        Guid userId,
        UpdatePrivacySettingsRequest request,
        CancellationToken cancellationToken = default)
    {
        var settings = await EnsureCreatedAsync(userId, cancellationToken);
        settings.Update(
            DateTimeOffset.UtcNow,
            request.DefaultPostPrivacy,
            request.FriendRequestPolicy,
            request.FriendListVisibility,
            request.FollowListVisibility,
            request.BirthdayVisibility);

        await userPrivacySettingsRepository.UpdateAsync(
            settings,
            autoSave: true,
            cancellationToken: cancellationToken);

        return UsersMapper.ToPrivacySettingsResponse(settings);
    }

    public async Task<PostPrivacy> GetDefaultPostPrivacyAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
        => (await EnsureCreatedAsync(userId, cancellationToken)).DefaultPostPrivacy;
}
