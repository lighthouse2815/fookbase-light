using Fookbase.Api.Modules.Friends.Mappers;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Domain.ValueObjects;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Messages.Hubs;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Services;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Modules.Profile.Entities;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.SignalR;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class FriendsService(
    FriendsRepository repository,
    FookbaseUnitOfWork unitOfWork,
    IHubContext<MessagesHub> hubContext,
    NotificationService notificationService,
    NotificationVisibilityService notificationVisibility,
    IDataProtectionProvider protectionProvider,
    TimeProvider timeProvider)
{
    public const int DefaultPageSize = 20;
    public const int MaximumPageSize = 100;
    public const int DefaultFollowPageSize = 20;
    public const int MaximumFollowPageSize = 100;

    public async Task<ApplicationResult<FriendRequestResponse>> SendRequestAsync(
        Guid actorUserId,
        Guid receiverUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == receiverUserId)
        {
            return SelfFailure<FriendRequestResponse>("send a friend request to");
        }

        return await SendRequestCoreAsync(actorUserId, receiverUserId, cancellationToken);
    }

    public async Task<ApplicationResult<FriendResponse>> AcceptRequestAsync(
        Guid actorUserId,
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        await AcceptRequestCoreAsync(actorUserId, requestId, cancellationToken);

    public async Task<ApplicationResult> DeclineRequestAsync(
        Guid actorUserId,
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        Map(await DeclineRequestCoreAsync(actorUserId, requestId, cancellationToken));

    public async Task<ApplicationResult> CancelRequestAsync(
        Guid actorUserId,
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        Map(await CancelRequestCoreAsync(actorUserId, requestId, cancellationToken));

    public async Task<ApplicationResult> UnfriendAsync(
        Guid actorUserId,
        Guid otherUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == otherUserId)
        {
            return ApplicationResult.Failure(SelfError("unfriend"));
        }

        return Map(await UnfriendCoreAsync(actorUserId, otherUserId, cancellationToken));
    }

    public async Task<ApplicationResult> FollowAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            return ApplicationResult.Failure(SelfError("follow"));
        }

        return Map(await FollowCoreAsync(actorUserId, targetUserId, cancellationToken));
    }

    public async Task<ApplicationResult> UnfollowAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == targetUserId)
        {
            return ApplicationResult.Failure(SelfError("unfollow"));
        }

        return Map(await UnfollowCoreAsync(actorUserId, targetUserId, cancellationToken));
    }

    public Task<ApplicationResult<CursorPageResponse<UserFollowResponse>>> GetFollowersAsync(
        Guid viewerUserId,
        Guid targetUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default) =>
        GetFollowPageAsync(viewerUserId, targetUserId, "followers", cursor, limit, cancellationToken);

    public Task<ApplicationResult<CursorPageResponse<UserFollowResponse>>> GetFollowingAsync(
        Guid viewerUserId,
        Guid targetUserId,
        string? cursor,
        int limit,
        CancellationToken cancellationToken = default) =>
        GetFollowPageAsync(viewerUserId, targetUserId, "following", cursor, limit, cancellationToken);

    public async Task<ApplicationResult> BlockAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == blockedUserId)
        {
            return ApplicationResult.Failure(SelfError("block"));
        }

        return Map(await BlockCoreAsync(actorUserId, blockedUserId, cancellationToken));
    }

    public async Task<ApplicationResult> UnblockAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == blockedUserId)
        {
            return ApplicationResult.Failure(SelfError("unblock"));
        }

        return Map(await UnblockCoreAsync(actorUserId, blockedUserId, cancellationToken));
    }

    public async Task<ApplicationResult<PagedResponse<FriendResponse>>> GetFriendsAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        ApplicationResult<PagedResponse<FriendResponse>>.Success(
            await GetFriendsCoreAsync(actorUserId, offset, limit, cancellationToken));

    public async Task<ApplicationResult<PagedResponse<FriendResponse>>> GetVisibleFriendsAsync(
        Guid viewerUserId,
        Guid targetUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (!await CanViewRelationshipListAsync(
                viewerUserId, targetUserId, settings => settings.FriendListVisibility, cancellationToken))
        {
            return ApplicationResult<PagedResponse<FriendResponse>>.Failure(
                ToApplicationError(FriendsOperationError.USER_NOT_FOUND));
        }

        return ApplicationResult<PagedResponse<FriendResponse>>.Success(
            await GetFriendsCoreAsync(targetUserId, offset, limit, cancellationToken));
    }

    public async Task<ApplicationResult<PagedResponse<FriendRequestResponse>>> GetIncomingRequestsAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        ApplicationResult<PagedResponse<FriendRequestResponse>>.Success(
            await GetIncomingRequestsCoreAsync(actorUserId, offset, limit, cancellationToken));

    public async Task<ApplicationResult<PagedResponse<FriendRequestResponse>>> GetOutgoingRequestsAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        ApplicationResult<PagedResponse<FriendRequestResponse>>.Success(
            await GetOutgoingRequestsCoreAsync(actorUserId, offset, limit, cancellationToken));

    public async Task<ApplicationResult<PagedResponse<BlockedUserResponse>>> GetBlockedUsersAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        ApplicationResult<PagedResponse<BlockedUserResponse>>.Success(
            await GetBlockedUsersCoreAsync(actorUserId, offset, limit, cancellationToken));

    public async Task<ApplicationResult<PagedResponse<FriendNotificationResponse>>> GetUnreadNotificationsAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        ApplicationResult<PagedResponse<FriendNotificationResponse>>.Success(
            await GetUnreadNotificationsCoreAsync(actorUserId, offset, limit, cancellationToken));

    public async Task<ApplicationResult> MarkNotificationReadAsync(
        Guid actorUserId,
        Guid notificationId,
        CancellationToken cancellationToken = default)
    {
        var notification = await notificationService.FriendRequestNotifications(actorUserId).SingleOrDefaultAsync(
            item => item.Id == notificationId || item.LegacyFriendNotificationId == notificationId,
            cancellationToken);
        if (notification is null)
        {
            return ApplicationResult.Failure(ToApplicationError(FriendsOperationError.NOTIFICATION_NOT_FOUND));
        }

        await notificationService.MarkReadAsync(actorUserId, notification.Id, cancellationToken);
        return ApplicationResult.Success();
    }

    public async Task<ApplicationResult<MutualFriendsResponse>> GetMutualFriendsAsync(
        Guid actorUserId,
        Guid otherUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == otherUserId)
        {
            return SelfFailure<MutualFriendsResponse>("query mutual friends with");
        }

        return Map(await GetMutualFriendsCoreAsync(
            actorUserId,
            otherUserId,
            offset,
            limit,
            cancellationToken));
    }

    private async Task<ApplicationResult<FriendRequestResponse>> SendRequestCoreAsync(
        Guid senderUserId,
        Guid receiverUserId,
        CancellationToken cancellationToken = default)
    {
        var pair = UserPair.Create(senderUserId, receiverUserId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await AcquirePairLockAsync(pair, cancellationToken);

        if (await IsBlockedAsync(senderUserId, receiverUserId, cancellationToken))
        {
            return Map(await RollbackFailureAsync<FriendRequestResponse>(
                transaction,
                FriendsOperationError.RELATIONSHIP_BLOCKED,
                cancellationToken));
        }

        if (!await CanSendFriendRequestAsync(senderUserId, receiverUserId, cancellationToken))
        {
            return Map(await RollbackFailureAsync<FriendRequestResponse>(
                transaction,
                FriendsOperationError.FRIEND_REQUEST_RESTRICTED,
                cancellationToken));
        }

        if (await FriendshipExistsAsync(pair, cancellationToken))
        {
            return Map(await RollbackFailureAsync<FriendRequestResponse>(
                transaction,
                FriendsOperationError.ALREADY_FRIENDS,
                cancellationToken));
        }

        if (await PendingRequestExistsAsync(pair, cancellationToken))
        {
            return Map(await RollbackFailureAsync<FriendRequestResponse>(
                transaction,
                FriendsOperationError.PENDING_REQUEST_EXISTS,
                cancellationToken));
        }

        var now = timeProvider.GetUtcNow();
        var request = new FriendRequest(senderUserId, receiverUserId, now);
        await repository.InsertAsync(request, cancellationToken: cancellationToken);
        var generalNotification = await notificationService.QueueAsync(
            receiverUserId,
            senderUserId,
            NotificationType.FRIEND_REQUEST_RECEIVED,
            NotificationEntityType.FRIEND_REQUEST,
            request.Id,
            cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (generalNotification is not null)
        {
            await PublishNotificationAsync(generalNotification, cancellationToken);
            await notificationService.PublishAsync(generalNotification, cancellationToken);
        }
        return ApplicationResult<FriendRequestResponse>.Success(FriendsMapper.ToRequestResponse(request));
    }

    private async Task<ApplicationResult<FriendResponse>> AcceptRequestCoreAsync(
        Guid actorUserId,
        Guid requestId,
        CancellationToken cancellationToken = default)
    {
        var snapshot = await repository.FindRequestSnapshotAsync(requestId, cancellationToken);
        if (snapshot is null)
        {
            return ApplicationResult<FriendResponse>.Failure(ToApplicationError(FriendsOperationError.REQUEST_NOT_FOUND));
        }

        var pair = UserPair.Create(snapshot.User1Id, snapshot.User2Id);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await AcquirePairLockAsync(pair, cancellationToken);
        var request = await repository.GetRequestForUpdateAsync(requestId, cancellationToken);

        if (actorUserId != request.ReceiverUserId)
        {
            return Map(await RollbackFailureAsync<FriendResponse>(
                transaction,
                FriendsOperationError.FORBIDDEN,
                cancellationToken));
        }

        if (request.Status != FriendRequestStatus.PENDING)
        {
            return Map(await RollbackFailureAsync<FriendResponse>(
                transaction,
                FriendsOperationError.REQUEST_NOT_PENDING,
                cancellationToken));
        }

        if (await IsBlockedAsync(request.SenderUserId, request.ReceiverUserId, cancellationToken))
        {
            return Map(await RollbackFailureAsync<FriendResponse>(
                transaction,
                FriendsOperationError.RELATIONSHIP_BLOCKED,
                cancellationToken));
        }

        if (await FriendshipExistsAsync(pair, cancellationToken))
        {
            return Map(await RollbackFailureAsync<FriendResponse>(
                transaction,
                FriendsOperationError.ALREADY_FRIENDS,
                cancellationToken));
        }

        var now = timeProvider.GetUtcNow();
        request.Accept(actorUserId, now);
        var friendship = new Friendship(pair.UserId1, pair.UserId2, now);
        repository.AddFriendship(friendship);
        var follows = await repository.QueryUserFollowsForUpdate()
            .Where(follow =>
                (follow.FollowerUserId == request.SenderUserId && follow.FollowingUserId == request.ReceiverUserId) ||
                (follow.FollowerUserId == request.ReceiverUserId && follow.FollowingUserId == request.SenderUserId))
            .ToListAsync(cancellationToken);
        if (!follows.Any(follow =>
                follow.FollowerUserId == request.SenderUserId &&
                follow.FollowingUserId == request.ReceiverUserId))
        {
            repository.AddUserFollow(new UserFollow(
                request.SenderUserId,
                request.ReceiverUserId,
                now));
        }

        if (!follows.Any(follow =>
                follow.FollowerUserId == request.ReceiverUserId &&
                follow.FollowingUserId == request.SenderUserId))
        {
            repository.AddUserFollow(new UserFollow(
                request.ReceiverUserId,
                request.SenderUserId,
                now));
        }

        var generalNotification = await notificationService.QueueAsync(
            request.SenderUserId,
            actorUserId,
            NotificationType.FRIEND_REQUEST_ACCEPTED,
            NotificationEntityType.FRIEND_REQUEST,
            request.Id,
            cancellationToken);

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (generalNotification is not null)
        {
            await PublishNotificationAsync(generalNotification, cancellationToken);
            await notificationService.PublishAsync(generalNotification, cancellationToken);
        }
        return ApplicationResult<FriendResponse>.Success(
            FriendsMapper.ToFriendResponse(friendship, friendship.OtherUserId(actorUserId)));
    }

    private Task<FriendsOperationError> DeclineRequestCoreAsync(
        Guid actorUserId,
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        ChangeRequestStatusAsync(
            actorUserId,
            requestId,
            requireReceiver: true,
            (request, now) => request.Decline(actorUserId, now),
            cancellationToken);

    private Task<FriendsOperationError> CancelRequestCoreAsync(
        Guid actorUserId,
        Guid requestId,
        CancellationToken cancellationToken = default) =>
        ChangeRequestStatusAsync(
            actorUserId,
            requestId,
            requireReceiver: false,
            (request, now) => request.Cancel(actorUserId, now),
            cancellationToken);

    private async Task<FriendsOperationError> UnfriendCoreAsync(
        Guid actorUserId,
        Guid otherUserId,
        CancellationToken cancellationToken = default)
    {
        var pair = UserPair.Create(actorUserId, otherUserId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await AcquirePairLockAsync(pair, cancellationToken);
        var friendship = await repository.FindFriendshipForUpdateAsync(pair, cancellationToken);
        if (friendship is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return FriendsOperationError.FRIENDSHIP_NOT_FOUND;
        }

        if (!friendship.Contains(actorUserId))
        {
            await transaction.RollbackAsync(cancellationToken);
            return FriendsOperationError.FORBIDDEN;
        }

        repository.RemoveFriendship(friendship);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return FriendsOperationError.NONE;
    }

    private async Task<FriendsOperationError> FollowCoreAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken)
    {
        var pair = UserPair.Create(actorUserId, targetUserId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await AcquirePairLockAsync(pair, cancellationToken);

        var target = await repository.FindFollowTargetAsync(targetUserId, cancellationToken);
        if (target is null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return FriendsOperationError.USER_NOT_FOUND;
        }

        if (!target.IsActive || !target.HasProfile)
        {
            await transaction.RollbackAsync(cancellationToken);
            return FriendsOperationError.USER_INELIGIBLE;
        }

        if (await IsBlockedAsync(actorUserId, targetUserId, cancellationToken))
        {
            await transaction.RollbackAsync(cancellationToken);
            return FriendsOperationError.RELATIONSHIP_BLOCKED;
        }

        if (await repository.IsFollowingAsync(actorUserId, targetUserId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return FriendsOperationError.NONE;
        }

        repository.AddUserFollow(new UserFollow(actorUserId, targetUserId, timeProvider.GetUtcNow()));
        Notification? generalNotification = null;
        if (!await FriendshipExistsAsync(pair, cancellationToken))
        {
            generalNotification = await notificationService.QueueAsync(
                targetUserId,
                actorUserId,
                NotificationType.USER_FOLLOWED,
                NotificationEntityType.USER_FOLLOW,
                actorUserId,
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (generalNotification is not null)
        {
            await notificationService.PublishAsync(generalNotification, cancellationToken);
        }

        return FriendsOperationError.NONE;
    }

    private async Task<FriendsOperationError> UnfollowCoreAsync(
        Guid actorUserId,
        Guid targetUserId,
        CancellationToken cancellationToken)
    {
        var pair = UserPair.Create(actorUserId, targetUserId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await AcquirePairLockAsync(pair, cancellationToken);
        var follow = await repository.FindFollowForUpdateAsync(actorUserId, targetUserId, cancellationToken);
        if (follow is not null)
        {
            repository.RemoveUserFollow(follow);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return FriendsOperationError.NONE;
    }

    private async Task<FriendsOperationError> BlockCoreAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken = default)
    {
        var pair = UserPair.Create(actorUserId, blockedUserId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await AcquirePairLockAsync(pair, cancellationToken);

        if (await repository.HasBlockFromUserAsync(actorUserId, blockedUserId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return FriendsOperationError.NONE;
        }

        var now = timeProvider.GetUtcNow();
        repository.AddBlockedUser(new BlockedUser(actorUserId, blockedUserId, now));

        var friendship = await repository.FindFriendshipForUpdateAsync(pair, cancellationToken);
        if (friendship is not null)
        {
            repository.RemoveFriendship(friendship);
        }

        var follows = await repository.LoadFollowsBetweenUsersAsync(actorUserId, blockedUserId, cancellationToken);
        repository.RemoveUserFollows(follows);

        var pendingRequests = await repository.LoadPendingRequestsAsync(pair, cancellationToken);
        foreach (var pendingRequest in pendingRequests)
        {
            pendingRequest.CancelBecauseBlocked(now);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return FriendsOperationError.NONE;
    }

    private async Task<FriendsOperationError> UnblockCoreAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken = default)
    {
        var pair = UserPair.Create(actorUserId, blockedUserId);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await AcquirePairLockAsync(pair, cancellationToken);
        var block = await repository.FindBlockForUpdateAsync(actorUserId, blockedUserId, cancellationToken);
        if (block is not null)
        {
            repository.RemoveBlockedUser(block);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return FriendsOperationError.NONE;
    }

    private async Task<PagedResponse<FriendResponse>> GetFriendsCoreAsync(
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = repository.QueryUserFriendships(userId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderBy(friendship => friendship.User1Id == userId
                ? friendship.User2Id
                : friendship.User1Id)
            .Skip(offset)
            .Take(limit)
            .Select(friendship => new FriendResponse(
                friendship.User1Id == userId ? friendship.User2Id : friendship.User1Id,
                friendship.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        return new PagedResponse<FriendResponse>(items, offset, limit, total);
    }

    private async Task<ApplicationResult<CursorPageResponse<UserFollowResponse>>> GetFollowPageAsync(
        Guid viewerUserId,
        Guid targetUserId,
        string direction,
        string? cursorValue,
        int limit,
        CancellationToken cancellationToken)
    {
        if (!await CanViewRelationshipListAsync(
                viewerUserId, targetUserId, settings => settings.FollowListVisibility, cancellationToken))
        {
            return ApplicationResult<CursorPageResponse<UserFollowResponse>>.Failure(
                ToApplicationError(FriendsOperationError.USER_NOT_FOUND));
        }

        var cursor = FollowCursor.DecodeOrNull(
            cursorValue, viewerUserId, direction, targetUserId, protectionProvider);

        var isFollowers = direction == "followers";
        var (rows, total) = await repository.LoadFollowPageAsync(
            viewerUserId, targetUserId, isFollowers, cursor, limit, cancellationToken);
        var page = rows.Take(limit).ToList();
        var nextCursor = rows.Count > limit
            ? new FollowCursor(page[^1].FollowedAtUtc, page[^1].UserId)
                .Encode(viewerUserId, direction, targetUserId, protectionProvider)
            : null;
        return ApplicationResult<CursorPageResponse<UserFollowResponse>>.Success(
            new CursorPageResponse<UserFollowResponse>(
                page.Select(FriendsMapper.ToFollowResponse).ToList(),
                nextCursor,
                total));
    }

    private Task<PagedResponse<FriendRequestResponse>> GetIncomingRequestsCoreAsync(
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        GetRequestsAsync(
            incoming: true,
            userId,
            offset,
            limit,
            cancellationToken);

    private Task<PagedResponse<FriendRequestResponse>> GetOutgoingRequestsCoreAsync(
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default) =>
        GetRequestsAsync(
            incoming: false,
            userId,
            offset,
            limit,
            cancellationToken);

    private async Task<PagedResponse<BlockedUserResponse>> GetBlockedUsersCoreAsync(
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = repository.QueryBlocksByUser(userId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(block => block.CreatedAtUtc)
            .ThenBy(block => block.BlockedAccountId)
            .Skip(offset)
            .Take(limit)
            .Select(block => new BlockedUserResponse(block.BlockedAccountId, block.CreatedAtUtc))
            .ToListAsync(cancellationToken);
        return new PagedResponse<BlockedUserResponse>(items, offset, limit, total);
    }

    private async Task<PagedResponse<FriendNotificationResponse>> GetUnreadNotificationsCoreAsync(
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = notificationVisibility.VisibleFriendRequestNotifications(userId).AsNoTracking()
            .Where(notification => !notification.IsRead);
        var total = await query.CountAsync(cancellationToken);
        var notifications = await query
            .OrderByDescending(notification => notification.CreatedAtUtc)
            .ThenByDescending(notification => notification.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        return new PagedResponse<FriendNotificationResponse>(
            notifications.Select(FriendsMapper.ToNotificationResponse).ToList(),
            offset,
            limit,
            total);
    }

    private async Task<FriendsOperationResult<MutualFriendsResponse>> GetMutualFriendsCoreAsync(
        Guid userId,
        Guid otherUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var firstFriends = FriendIds(userId);
        var secondFriends = FriendIds(otherUserId);
        var mutual = firstFriends.Intersect(secondFriends);
        var total = await mutual.CountAsync(cancellationToken);
        var userIds = await mutual.OrderBy(id => id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        return FriendsOperationResult<MutualFriendsResponse>.Success(
            new MutualFriendsResponse(total, userIds, offset, limit));
    }

    private async Task<FriendsOperationError> ChangeRequestStatusAsync(
        Guid actorUserId,
        Guid requestId,
        bool requireReceiver,
        Action<FriendRequest, DateTimeOffset> change,
        CancellationToken cancellationToken)
    {
        var snapshot = await repository.FindRequestSnapshotAsync(requestId, cancellationToken);
        if (snapshot is null)
        {
            return FriendsOperationError.REQUEST_NOT_FOUND;
        }

        var pair = UserPair.Create(snapshot.User1Id, snapshot.User2Id);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await AcquirePairLockAsync(pair, cancellationToken);
        var request = await repository.GetRequestForUpdateAsync(requestId, cancellationToken);
        var authorizedUserId = requireReceiver ? request.ReceiverUserId : request.SenderUserId;
        if (actorUserId != authorizedUserId)
        {
            await transaction.RollbackAsync(cancellationToken);
            return FriendsOperationError.FORBIDDEN;
        }

        if (request.Status != FriendRequestStatus.PENDING)
        {
            await transaction.RollbackAsync(cancellationToken);
            return FriendsOperationError.REQUEST_NOT_PENDING;
        }

        change(request, timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return FriendsOperationError.NONE;
    }

    private async Task<PagedResponse<FriendRequestResponse>> GetRequestsAsync(
        bool incoming,
        Guid userId,
        int offset,
        int limit,
        CancellationToken cancellationToken)
    {
        var query = repository.QueryRequestsForUser(incoming, userId);
        var total = await query.CountAsync(cancellationToken);
        var requests = await query.OrderByDescending(request => request.CreatedAtUtc)
            .ThenBy(request => request.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        return new PagedResponse<FriendRequestResponse>(
            requests.Select(FriendsMapper.ToRequestResponse).ToList(),
            offset,
            limit,
            total);
    }

    private IQueryable<Guid> FriendIds(Guid userId) =>
        repository.QueryFriendIds(userId);

    private Task<bool> IsBlockedAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken) =>
        repository.IsBlockedAsync(firstUserId, secondUserId, cancellationToken);

    private Task<bool> FriendshipExistsAsync(UserPair pair, CancellationToken cancellationToken) =>
        repository.FriendshipExistsAsync(pair, cancellationToken);

    private Task<bool> PendingRequestExistsAsync(UserPair pair, CancellationToken cancellationToken) =>
        repository.PendingRequestExistsAsync(pair, cancellationToken);

    private async Task<bool> CanViewRelationshipListAsync(
        Guid viewerUserId,
        Guid ownerUserId,
        Func<UserPrivacySettings, RelationshipListVisibility> visibilitySelector,
        CancellationToken cancellationToken)
    {
        var ownerExists = await repository.VisibleProfileExistsAsync(ownerUserId, viewerUserId, cancellationToken);
        if (!ownerExists || viewerUserId == ownerUserId)
        {
            return ownerExists;
        }

        var settings = await repository.FindPrivacySettingsAsync(ownerUserId, cancellationToken);
        return (settings is null ? RelationshipListVisibility.PUBLIC : visibilitySelector(settings)) switch
        {
            RelationshipListVisibility.PUBLIC => true,
            RelationshipListVisibility.FRIENDS => await FriendshipExistsAsync(
                UserPair.Create(viewerUserId, ownerUserId), cancellationToken),
            _ => false
        };
    }

    private async Task<bool> CanSendFriendRequestAsync(
        Guid senderUserId,
        Guid receiverUserId,
        CancellationToken cancellationToken)
    {
        var policy = await repository.FindFriendRequestPolicyAsync(receiverUserId, cancellationToken) ?? FriendRequestPolicy.EVERYONE;
        return policy != FriendRequestPolicy.FRIENDS_OF_FRIENDS ||
               await FriendIds(senderUserId).Intersect(FriendIds(receiverUserId)).AnyAsync(cancellationToken);
    }

    private Task<int> AcquirePairLockAsync(UserPair pair, CancellationToken cancellationToken) =>
        repository.LockRelationshipPairAsync(PairLockKey(pair), cancellationToken);

    private static string PairLockKey(UserPair pair) =>
        $"{pair.UserId1:N}:{pair.UserId2:N}";

    private async Task PublishNotificationAsync(
        Notification notification,
        CancellationToken cancellationToken)
    {
        try
        {
            await hubContext.Clients.User(notification.RecipientUserId.ToString()).SendAsync(
                "FriendNotificationReceived",
                FriendsMapper.ToNotificationResponse(notification),
                cancellationToken);
        }
        catch
        {
            // The notification is persisted and will be fetched when the recipient reconnects.
        }
    }

    private static ApplicationResult<T> Map<T>(FriendsOperationResult<T> result) =>
        result.Succeeded
            ? ApplicationResult<T>.Success(result.Value!)
            : ApplicationResult<T>.Failure(ToApplicationError(result.Error));

    private static ApplicationResult Map(FriendsOperationError error) =>
        error == FriendsOperationError.NONE
            ? ApplicationResult.Success()
            : ApplicationResult.Failure(ToApplicationError(error));

    private static ApplicationResult<T> SelfFailure<T>(string operation) =>
        ApplicationResult<T>.Failure(SelfError(operation));

    private static ApplicationError SelfError(string operation) =>
        new(
            "self_relationship_not_allowed",
            $"A user cannot {operation} themselves.",
            ApplicationErrorType.VALIDATION);

    private static ApplicationError ToApplicationError(FriendsOperationError error) => error switch
    {
        FriendsOperationError.REQUEST_NOT_FOUND => new(
            "request_not_found", "The friend request was not found.", ApplicationErrorType.NOT_FOUND),
        FriendsOperationError.USER_NOT_FOUND => new(
            "user_not_found", "The user was not found.", ApplicationErrorType.NOT_FOUND),
        FriendsOperationError.USER_INELIGIBLE => new(
            "user_ineligible", "The user is not eligible for this relationship operation.", ApplicationErrorType.CONFLICT),
        FriendsOperationError.NOTIFICATION_NOT_FOUND => new(
            "notification_not_found", "The notification was not found.", ApplicationErrorType.NOT_FOUND),
        FriendsOperationError.FRIENDSHIP_NOT_FOUND => new(
            "friendship_not_found", "The friendship was not found.", ApplicationErrorType.NOT_FOUND),
        FriendsOperationError.FORBIDDEN => new(
            ErrorCode.FORBIDDEN, "You are not allowed to perform this operation.", ApplicationErrorType.FORBIDDEN),
        FriendsOperationError.ALREADY_FRIENDS => new(
            "already_friends", "The users are already friends.", ApplicationErrorType.CONFLICT),
        FriendsOperationError.PENDING_REQUEST_EXISTS => new(
            "pending_request_exists", "A pending friend request already exists.", ApplicationErrorType.CONFLICT),
        FriendsOperationError.RELATIONSHIP_BLOCKED => new(
            "relationship_unavailable", "This relationship operation is unavailable.", ApplicationErrorType.CONFLICT),
        FriendsOperationError.FRIEND_REQUEST_RESTRICTED => new(
            "friend_request_restricted", "This user only accepts requests from friends of friends.", ApplicationErrorType.FORBIDDEN),
        FriendsOperationError.REQUEST_NOT_PENDING => new(
            "request_not_pending", "The friend request is no longer pending.", ApplicationErrorType.CONFLICT),
        _ => throw new ArgumentOutOfRangeException(nameof(error), error, null)
    };

    private static async Task<FriendsOperationResult<T>> RollbackFailureAsync<T>(
        Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction,
        FriendsOperationError error,
        CancellationToken cancellationToken)
    {
        await transaction.RollbackAsync(cancellationToken);
        return FriendsOperationResult<T>.Failure(error);
    }

    private enum FriendsOperationError
    {
        NONE,
        REQUEST_NOT_FOUND,
        USER_NOT_FOUND,
        USER_INELIGIBLE,
        NOTIFICATION_NOT_FOUND,
        FRIENDSHIP_NOT_FOUND,
        FORBIDDEN,
        ALREADY_FRIENDS,
        PENDING_REQUEST_EXISTS,
        RELATIONSHIP_BLOCKED,
        FRIEND_REQUEST_RESTRICTED,
        REQUEST_NOT_PENDING
    }

    private sealed record FriendsOperationResult<T>(T? Value, FriendsOperationError Error)
    {
        public bool Succeeded => Error == FriendsOperationError.NONE;

        public static FriendsOperationResult<T> Success(T value) =>
            new(value, FriendsOperationError.NONE);

        public static FriendsOperationResult<T> Failure(FriendsOperationError error) =>
            new(default, error);
    }
}
