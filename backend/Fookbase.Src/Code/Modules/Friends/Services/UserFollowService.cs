using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Mappers;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.DataProtection;
using Volo.Abp.Domain.Repositories;
using static Fookbase.Api.Modules.Friends.Common.FriendsOperationErrors;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class UserFollowService(
    UserFollowRepository userFollowRepository,
    FriendshipRepository friendshipRepository,
    UserBlockRepository userBlockRepository,
    RelationshipQueryService relationshipQueryService,
    UserProfileRepository userProfileRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    NotificationService notificationService,
    IDataProtectionProvider dataProtectionProvider,
    TimeProvider timeProvider)
{
    public async Task FollowAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            throw new BusinessException(SelfError("follow"));
        }

        var pair = UserPair.Create(actorUserId, targetUserId);
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);

        var target = await userFollowRepository.FindFollowTargetAsync(targetUserId, cancellationToken);
        if (target is null)
        {
            throw new BusinessException(USER_NOT_FOUND);
        }

        if (!target.IsActive || !target.HasProfile)
        {
            throw new BusinessException(USER_INELIGIBLE);
        }

        if (await userBlockRepository.IsBlockedAsync(actorUserId, targetUserId, cancellationToken))
        {
            throw new BusinessException(RELATIONSHIP_BLOCKED);
        }

        if (await userFollowRepository.IsFollowingAsync(actorUserId, targetUserId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        userFollowRepository.AddUserFollow(new UserFollow(actorUserId, targetUserId, timeProvider.GetUtcNow()));
        Notification? generalNotification = null;
        if (!await friendshipRepository.AnyAsync(UserPair.MatchesFriendship(pair), cancellationToken))
        {
            generalNotification = await notificationService.QueueAsync(
                targetUserId,
                actorUserId,
                NotificationType.USER_FOLLOWED,
                NotificationEntityType.USER_FOLLOW,
                actorUserId,
                cancellationToken);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (generalNotification is not null)
        {
            await notificationService.PublishAsync(generalNotification, cancellationToken);
        }
    }

    public async Task UnfollowAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            throw new BusinessException(SelfError("unfollow"));
        }

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var follow = await userFollowRepository.FindFollowForUpdateAsync(actorUserId, targetUserId, cancellationToken);
        if (follow is not null)
        {
            userFollowRepository.RemoveUserFollow(follow);
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    internal async Task AddMissingMutualFollowsAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken)
    {
        var existingFollows = await userFollowRepository.LoadFollowsBetweenUsersAsync(
            firstUserId, secondUserId, cancellationToken);
        var followedAtUtc = timeProvider.GetUtcNow();

        if (!existingFollows.Any(follow =>
                follow.FollowerUserId == firstUserId && follow.FollowingUserId == secondUserId))
        {
            userFollowRepository.AddUserFollow(new UserFollow(firstUserId, secondUserId, followedAtUtc));
        }

        if (!existingFollows.Any(follow =>
                follow.FollowerUserId == secondUserId && follow.FollowingUserId == firstUserId))
        {
            userFollowRepository.AddUserFollow(new UserFollow(secondUserId, firstUserId, followedAtUtc));
        }
    }

    internal async Task RemoveFollowsBetweenUsersAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken)
    {
        var follows = await userFollowRepository.LoadFollowsBetweenUsersAsync(
            firstUserId, secondUserId, cancellationToken);
        userFollowRepository.RemoveUserFollows(follows);
    }

    public Task<CursorPageResponse<UserFollowResponse>> GetFollowersAsync(
        Guid viewerUserId,
        Guid targetUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default,
        string? search = null) =>
        GetFollowPageAsync(viewerUserId, targetUserId, "followers", cursor, limit, cancellationToken, search);

    public Task<CursorPageResponse<UserFollowResponse>> GetFollowingAsync(
        Guid viewerUserId,
        Guid targetUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default,
        string? search = null) =>
        GetFollowPageAsync(viewerUserId, targetUserId, "following", cursor, limit, cancellationToken, search);

    private async Task<CursorPageResponse<UserFollowResponse>> GetFollowPageAsync(
        Guid viewerUserId,
        Guid targetUserId,
        string direction,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken,
        string? search)
    {
        if (!await relationshipQueryService.CanViewRelationshipListAsync(
                viewerUserId, targetUserId, isFollowList: true, cancellationToken))
        {
            throw new BusinessException(USER_NOT_FOUND);
        }

        var cursor = FollowCursor.DecodeOrNull(
            cursorValue, viewerUserId, direction, targetUserId, dataProtectionProvider);

        var isFollowers = direction == "followers";
        var (rows, total) = await userFollowRepository.LoadFollowPageAsync(
            viewerUserId, targetUserId, isFollowers, cursor, limit, cancellationToken, search);
        var page = rows.Take(limit).ToList();
        var nextCursor = rows.Count > limit
            ? new FollowCursor(page[^1].FollowedAtUtc, page[^1].UserId)
                .Encode(viewerUserId, direction, targetUserId, dataProtectionProvider)
            : null;
        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync(
            page.Select(row => row.UserId), cancellationToken);
        return new CursorPageResponse<UserFollowResponse>(
            page.Select(row => UserFollowMapper.ToFollowResponse(row,
                profiles.GetValueOrDefault(row.UserId)?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar())).ToList(),
            nextCursor,
            total);
    }
}
