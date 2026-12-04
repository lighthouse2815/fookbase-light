using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Mappers;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;
using static Fookbase.Api.Modules.Friends.Common.FriendsOperationErrors;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class UserBlockService(
    UserBlockRepository userBlockRepository,
    FriendshipRepository friendshipRepository,
    UserFollowService userFollowService,
    FriendRequestRepository friendRequestRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    TimeProvider timeProvider)
{
    public async Task BlockAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == blockedUserId)
        {
            throw new BusinessException(SelfError("block"));
        }

        var pair = UserPair.Create(actorUserId, blockedUserId);
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);

        if (await userBlockRepository.HasBlockFromUserAsync(actorUserId, blockedUserId, cancellationToken))
        {
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var now = timeProvider.GetUtcNow();
        userBlockRepository.AddBlockedUser(new UserBlock(actorUserId, blockedUserId, now));

        var friendship = await friendshipRepository.FindAsync(
            UserPair.MatchesFriendship(pair),
            includeDetails: false,
            cancellationToken: cancellationToken);
        if (friendship is not null)
        {
            await friendshipRepository.DeleteAsync(friendship, cancellationToken: cancellationToken);
        }

        await userFollowService.RemoveFollowsBetweenUsersAsync(actorUserId, blockedUserId, cancellationToken);

        var pendingRequest = await friendRequestRepository.FindAsync(
            UserPair.MatchesPendingFriendRequest(pair),
            includeDetails: false,
            cancellationToken: cancellationToken);
        pendingRequest?.CancelBecauseBlocked(now);

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task UnblockAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == blockedUserId)
        {
            throw new BusinessException(SelfError("unblock"));
        }

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var block = await userBlockRepository.FindBlockForUpdateAsync(actorUserId, blockedUserId, cancellationToken);
        if (block is not null)
        {
            userBlockRepository.RemoveBlockedUser(block);
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<PagedResponse<BlockedUserResponse>> GetBlockedUsersAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var query = userBlockRepository.QueryBlocksByUser(actorUserId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(block => block.CreatedAtUtc)
            .ThenBy(block => block.BlockedUserId)
            .Skip(offset)
            .Take(limit)
            .Select(UserBlockMapper.ProjectBlockedUserResponse)
            .ToListAsync(cancellationToken);
        return new PagedResponse<BlockedUserResponse>(items, offset, limit, total);
    }
}
