using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Profile.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Npgsql;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class UserBlockService(
    UserBlockRepository userBlockRepository,
    FriendshipRepository friendshipRepository,
    UserFollowRepository userFollowRepository,
    FriendRequestRepository friendRequestRepository,
    UserProfileRepository userProfileRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork)
{
    internal Task<bool> IsBlockedAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken = default) =>
        userBlockRepository.AnyAsync(
            UserPair.MatchesBlocksBetweenUsers(firstUserId, secondUserId),
            cancellationToken);

    internal async Task EnsureNotBlockedAsync(
        Guid firstUserId,
        Guid secondUserId,
        CancellationToken cancellationToken,
        ErrorCode? errorCode = null)
    {
        if (await IsBlockedAsync(firstUserId, secondUserId, cancellationToken))
        {
            throw new BusinessException(errorCode ?? ErrorCode.RELATIONSHIP_BLOCKED);
        }
    }

    public async Task<IReadOnlyDictionary<Guid, RelationshipStatus>> GetStatusesAsync(
        Guid actorUserId,
        IReadOnlyCollection<Guid> otherUserIds,
        CancellationToken cancellationToken = default)
    {
        var statuses = otherUserIds.Distinct().ToDictionary(
            userId => userId,
            userId => new RelationshipStatus(userId == actorUserId ? "self" : "none"));

        var relationshipUserIds = statuses.Keys.Where(
            userId => userId != actorUserId).ToArray();

        if (relationshipUserIds.Length == 0) return statuses;

        var pendingRequests = await friendRequestRepository.LoadPendingRequestRowsAsync(
            actorUserId, 
            relationshipUserIds, 
            cancellationToken);

        // request
        foreach (var request in pendingRequests)
        {
            var otherUserId = request.SenderUserId == actorUserId
                ? request.ReceiverUserId
                : request.SenderUserId;

            statuses[otherUserId] = new RelationshipStatus(
                request.SenderUserId == actorUserId ? "request_sent" : "request_received",
                request.Id);
        }

        var friendUserIds = await friendshipRepository.LoadFriendUserIdsAsync(
            actorUserId, 
            relationshipUserIds, 
            cancellationToken);

        // friend  
        foreach (var friendUserId in friendUserIds)
        {
            statuses[friendUserId] = new RelationshipStatus("friends");
        }

        var blockedUserIds = await userBlockRepository.LoadBlockedUserIdsAsync(
            actorUserId, 
            relationshipUserIds, 
            cancellationToken);

        // blocked
        foreach (var blockedUserId in blockedUserIds)
        {
            statuses[blockedUserId] = new RelationshipStatus("blocked");
        }

        return statuses;
    }

    internal Task<HashSet<Guid>> GetBlockedUserIdsAsync(Guid userId, CancellationToken cancellationToken) =>
        userBlockRepository.LoadAllBlockedUserIdsAsync(userId, cancellationToken);

    public async Task<RelationshipAccessSnapshot> GetAccessSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var friendUserIds = await friendshipRepository.LoadAllFriendUserIdsAsync(userId, cancellationToken);
        var blockedUserIds = await GetBlockedUserIdsAsync(userId, cancellationToken);
        var followedUserIds = await userFollowRepository.LoadFollowedUserIdsAsync(userId, cancellationToken);

        return new RelationshipAccessSnapshot(friendUserIds, blockedUserIds, followedUserIds);
    }

    public async Task BlockAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == blockedUserId)
        {
            throw new BusinessException(ErrorCode.SELF_BLOCK_NOT_ALLOWED);
        }

        if (await userBlockRepository.AnyAsync(
            block => block.BlockerUserId == actorUserId && block.BlockedUserId == blockedUserId,
            cancellationToken))
        {
            throw new BusinessException(ErrorCode.BLOCK_ALREADY_EXISTS);
        }

        var pair = UserPair.Create(actorUserId, blockedUserId);
        var now = DateTimeOffset.UtcNow;
        await userBlockRepository.InsertAsync(
            new UserBlock(actorUserId, blockedUserId, now),
            autoSave: false,
            cancellationToken: cancellationToken);

        var friendship = await friendshipRepository.FindAsync(
            UserPair.MatchesFriendship(pair),
            includeDetails: false,
            cancellationToken: cancellationToken);

        if (friendship is not null)
        {
            await friendshipRepository.DeleteAsync(
                friendship,
                cancellationToken: cancellationToken);
        }

        await userFollowRepository.DeleteAsync(
            UserPair.MatchesFollowsBetweenUsers(actorUserId, blockedUserId),
            autoSave: false,
            cancellationToken: cancellationToken);

        var pendingRequest = await friendRequestRepository.FindAsync(
            UserPair.MatchesPendingFriendRequest(pair),
            includeDetails: false,
            cancellationToken: cancellationToken);

        pendingRequest?.CancelBecauseBlocked(now);

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task UnblockAsync(
        Guid actorUserId,
        Guid blockedUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == blockedUserId)
        {
            throw new BusinessException(ErrorCode.SELF_UNBLOCK_NOT_ALLOWED);
        }

        var block = await userBlockRepository.FindAsync(
            item => item.BlockerUserId == actorUserId && item.BlockedUserId == blockedUserId,
            includeDetails: false,
            cancellationToken: cancellationToken)
            ?? throw new BusinessException(ErrorCode.BLOCK_NOT_FOUND);

        await userBlockRepository.DeleteAsync(
            block, 
            autoSave: true, 
            cancellationToken: cancellationToken);
    }

    public async Task<PagedResponse<BlockedUserResponse>> GetBlockedUsersAsync(
        Guid actorUserId,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var page = await userBlockRepository.LoadBlockedUsersPageAsync(
            actorUserId, 
            offset, 
            limit, 
            cancellationToken);

        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync(
            page.Items.Select(block => block.UserId),
            cancellationToken,
            viewerUserId: actorUserId,
            includeUsersBlockedByViewer: true);

        var items = page.Items.Select(
            block => block with { Profile = profiles.GetValueOrDefault(block.UserId) }).ToList();

        return page with { Items = items };
    }
}

public sealed record RelationshipStatus(
    string Status, 
    Guid? RequestId = null);

public sealed record RelationshipAccessSnapshot(
    IReadOnlySet<Guid> FriendUserIds,
    IReadOnlySet<Guid> BlockedUserIds,
    IReadOnlySet<Guid> FollowedUserIds);
