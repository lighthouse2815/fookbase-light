using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Friends.Services;
using Fookbase.Api.Modules.Posts.Domain.Enums;
using Fookbase.Api.Modules.Profile.DTOs.Requests;
using Fookbase.Api.Modules.Profile.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Modules.Profile.Entities;
using Fookbase.Api.Modules.Profile.Mappers;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Profile.Services;

public sealed class UserPrivacySettingsService(
    UserPrivacySettingsRepository userPrivacySettingsRepository,
    UserBlockService userBlockService,
    FriendshipRepository friendshipRepository)
{
    internal async Task<UserPrivacySettings> EnsureCreatedAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var settings = await userPrivacySettingsRepository.FindAsync(
            item => item.UserId == userId,
            includeDetails: false,
            cancellationToken: cancellationToken);

        if (settings is not null) return settings;

        return await userPrivacySettingsRepository.InsertAsync(
            new UserPrivacySettings(userId, DateTimeOffset.UtcNow),
            autoSave: true,
            cancellationToken: cancellationToken);
    }

    public async Task<UserPrivacySettingsResponse> GetAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
        => UserPrivacySettingsMapper.ToPrivacySettingsResponse(
            await EnsureCreatedAsync(userId, cancellationToken));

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

        return UserPrivacySettingsMapper.ToPrivacySettingsResponse(settings);
    }

    public async Task<PostPrivacy> GetDefaultPostPrivacyAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
        => (await EnsureCreatedAsync(userId, cancellationToken)).DefaultPostPrivacy;

    internal async Task EnsureCanViewRelationshipListAsync(
        Guid viewerUserId,
        Guid ownerUserId,
        bool isFollowList,
        CancellationToken cancellationToken)
    {
        if (viewerUserId == ownerUserId)
        {
            return;
        }

        await userBlockService.EnsureNotBlockedAsync(
            viewerUserId,
            ownerUserId,
            cancellationToken,
            errorCode: ErrorCode.USER_NOT_FOUND);

        var visibility = await userPrivacySettingsRepository.FindRelationshipListVisibilityAsync(
            ownerUserId, isFollowList, cancellationToken)
            ?? RelationshipListVisibility.PUBLIC;

        var canView = visibility switch
        {
            RelationshipListVisibility.PUBLIC => true,
            RelationshipListVisibility.FRIENDS => await friendshipRepository.AnyAsync(
                UserPair.MatchesFriendship(UserPair.Create(viewerUserId, ownerUserId)),
                cancellationToken),
            _ => false
        };

        if (!canView)
        {
            throw new BusinessException(ErrorCode.USER_NOT_FOUND);
        }
    }
}
