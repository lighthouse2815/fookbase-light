using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Mappers;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Profile.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class UserFollowService(
    UserFollowRepository userFollowRepository,
    UserManager<User> userManager,
    UserBlockService userBlockService,
    UserProfileService userProfileService,
    UserPrivacySettingsService userPrivacySettingsService,
    NotificationService notificationService)
{
    public async Task FollowAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            throw new BusinessException(ErrorCode.SELF_FOLLOW_NOT_ALLOWED);
        }

        if (!await userManager.Users.AnyAsync(
            user => user.Id == targetUserId && user.IsActive,
            cancellationToken))
        {
            var targetExists = await userManager.Users.AnyAsync(
                user => user.Id == targetUserId,
                cancellationToken);
                
            throw new BusinessException(targetExists ? ErrorCode.USER_INELIGIBLE : ErrorCode.USER_NOT_FOUND);
        }

        if (await userBlockService.IsBlockedAsync(actorUserId, targetUserId, cancellationToken))
        {
            throw new BusinessException(ErrorCode.RELATIONSHIP_BLOCKED);
        }

        if (await userFollowRepository.AnyAsync(
            follow => follow.FollowerUserId == actorUserId && follow.FollowingUserId == targetUserId,
            cancellationToken))
        {
            throw new BusinessException(ErrorCode.FOLLOW_ALREADY_EXISTS);
        }

        await userFollowRepository.InsertAsync(
            new UserFollow(
                actorUserId,
                targetUserId,
                DateTimeOffset.UtcNow),
            cancellationToken: cancellationToken);

        await notificationService.SaveAndSendAsync(
            targetUserId,
            actorUserId,
            NotificationType.USER_FOLLOWED,
            NotificationEntityType.USER_FOLLOW,
            actorUserId,
            cancellationToken);
    }

    public async Task UnfollowAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            throw new BusinessException(ErrorCode.SELF_UNFOLLOW_NOT_ALLOWED);
        }

        var follow = await userFollowRepository.FindAsync(
            item => item.FollowerUserId == actorUserId && item.FollowingUserId == targetUserId,
            includeDetails: false,
            cancellationToken: cancellationToken)
            ?? throw new BusinessException(ErrorCode.FOLLOW_NOT_FOUND);

        await userFollowRepository.DeleteAsync(
            follow, 
            autoSave: true, 
            cancellationToken: cancellationToken);
    }

    internal async Task AddMissingMutualFollowsAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken)
    {
        var existingFollows = await LoadFollowsBetweenUsersAsync(
            firstUserId, 
            secondUserId, 
            cancellationToken);

        var followedAtUtc = DateTimeOffset.UtcNow;

        var missingFollows = new List<UserFollow>();

        if (!existingFollows.Any(follow =>
                follow.FollowerUserId == firstUserId && follow.FollowingUserId == secondUserId))
        {
            missingFollows.Add(new UserFollow(firstUserId, secondUserId, followedAtUtc));
        }

        if (!existingFollows.Any(follow =>
                follow.FollowerUserId == secondUserId && follow.FollowingUserId == firstUserId))
        {
            missingFollows.Add(new UserFollow(secondUserId, firstUserId, followedAtUtc));
        }

        await userFollowRepository.InsertManyAsync(
            missingFollows, 
            autoSave: false, 
            cancellationToken: cancellationToken);
    }

    internal async Task RemoveFollowsBetweenUsersAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken)
    {
        var follows = await LoadFollowsBetweenUsersAsync(
            firstUserId, 
            secondUserId, 
            cancellationToken);

        await userFollowRepository.DeleteManyAsync(
            follows, 
            autoSave: false, 
            cancellationToken: cancellationToken);
    }

    private Task<List<UserFollow>> LoadFollowsBetweenUsersAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken) =>
        userFollowRepository.GetListAsync(
            UserPair.MatchesFollowsBetweenUsers(firstUserId, secondUserId),
            includeDetails: false,
            cancellationToken: cancellationToken);

    public Task<PagedResponse<UserFollowResponse>> GetFollowersAsync(
        Guid viewerUserId,
        Guid targetUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default,
        string? search = null) =>
        GetFollowPageAsync(
            viewerUserId,
            targetUserId,
            isFollowers: true,
            offset,
            limit,
            cancellationToken,
            search);

    public Task<PagedResponse<UserFollowResponse>> GetFollowingAsync(
        Guid viewerUserId,
        Guid targetUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default,
        string? search = null) =>
        GetFollowPageAsync(
            viewerUserId,
            targetUserId,
            isFollowers: false,
            offset,
            limit,
            cancellationToken,
            search);

    private async Task<PagedResponse<UserFollowResponse>> GetFollowPageAsync(
        Guid viewerUserId,
        Guid targetUserId,
        bool isFollowers,
        int offset,
        int limit,
        CancellationToken cancellationToken,
        string? search)
    {
        await userProfileService.EnsureActiveProfileAsync(
            targetUserId,
            cancellationToken);

        await userPrivacySettingsService.EnsureCanViewRelationshipListAsync(
            viewerUserId,
            targetUserId,
            isFollowList: true,
            cancellationToken);

        var (rows, total) = await userFollowRepository.LoadFollowPageAsync(
            viewerUserId, targetUserId, isFollowers, offset, limit, cancellationToken, search);

        var items = rows.Select(UserFollowMapper.ToFollowResponse).ToList();

        return new PagedResponse<UserFollowResponse>(items, offset, limit, total);
    }
}
