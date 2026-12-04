using Fookbase.Api.Modules.Friends.Common;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Modules.Profile.Repositories;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class RelationshipQueryService(
    FriendRequestRepository friendRequestRepository,
    FriendshipRepository friendshipRepository,
    UserBlockRepository userBlockRepository,
    UserFollowRepository userFollowRepository,
    UserProfileRepository userProfileRepository,
    UserPrivacySettingsRepository userPrivacySettingsRepository)
{
    public async Task<RelationshipStatusResponse> GetStatusAsync(
        Guid actorUserId,
        Guid otherUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == otherUserId)
        {
            return new RelationshipStatusResponse(otherUserId, "self");
        }

        var pair = UserPair.Create(actorUserId, otherUserId);
        if (await userBlockRepository.IsBlockedAsync(actorUserId, otherUserId, cancellationToken))
        {
            return new RelationshipStatusResponse(otherUserId, "blocked");
        }

        if (await friendshipRepository.AnyAsync(UserPair.MatchesFriendship(pair), cancellationToken))
        {
            return new RelationshipStatusResponse(otherUserId, "friends");
        }

        using var trackingScope = friendRequestRepository.DisableTracking();
        var pendingRequest = await friendRequestRepository.FindAsync(
            UserPair.MatchesPendingFriendRequest(pair),
            includeDetails: false,
            cancellationToken: cancellationToken);
        if (pendingRequest is null)
        {
            return new RelationshipStatusResponse(otherUserId, "none");
        }

        var status = pendingRequest.SenderUserId == actorUserId
            ? "request_sent"
            : "request_received";
        return new RelationshipStatusResponse(otherUserId, status, pendingRequest.Id);
    }

    public async Task<IReadOnlyDictionary<Guid, RelationshipStatusResponse>> GetStatusesAsync(
        Guid actorUserId,
        IReadOnlyCollection<Guid> otherUserIds,
        CancellationToken cancellationToken = default)
    {
        var userIds = otherUserIds.Distinct().ToArray();
        var statuses = userIds.ToDictionary(
            userId => userId,
            userId => new RelationshipStatusResponse(
                userId,
                userId == actorUserId ? "self" : "none"));
        var relationshipUserIds = userIds.Where(userId => userId != actorUserId).ToArray();
        if (relationshipUserIds.Length == 0)
        {
            return statuses;
        }

        var pendingRequests = await friendRequestRepository.LoadPendingRequestRowsAsync(
            actorUserId, relationshipUserIds, cancellationToken);

        foreach (var request in pendingRequests)
        {
            var otherUserId = request.SenderUserId == actorUserId
                ? request.ReceiverUserId
                : request.SenderUserId;
            statuses[otherUserId] = new RelationshipStatusResponse(
                otherUserId,
                request.SenderUserId == actorUserId ? "request_sent" : "request_received",
                request.Id);
        }

        var friendUserIds = await friendshipRepository.LoadFriendUserIdsAsync(
            actorUserId, relationshipUserIds, cancellationToken);
        foreach (var friendUserId in friendUserIds)
        {
            statuses[friendUserId] = new RelationshipStatusResponse(friendUserId, "friends");
        }

        var blockedUserIds = await userBlockRepository.LoadBlockedUserIdsAsync(
            actorUserId, relationshipUserIds, cancellationToken);
        foreach (var blockedUserId in blockedUserIds)
        {
            statuses[blockedUserId] = new RelationshipStatusResponse(blockedUserId, "blocked");
        }

        return statuses;
    }

    public async Task<RelationshipAccessSnapshot> GetAccessSnapshotAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var friendUserIds = await friendshipRepository.LoadAllFriendUserIdsAsync(userId, cancellationToken);
        var blockedUserIds = await userBlockRepository.LoadAllBlockedUserIdsAsync(userId, cancellationToken);
        var followedUserIds = await userFollowRepository.LoadFollowedUserIdsAsync(userId, cancellationToken);

        return new RelationshipAccessSnapshot(friendUserIds, blockedUserIds, followedUserIds);
    }

    internal async Task<bool> CanViewRelationshipListAsync(
        Guid viewerUserId,
        Guid ownerUserId,
        bool isFollowList,
        CancellationToken cancellationToken)
    {
        var hasActiveProfile = await userProfileRepository.AnyAsync(
            profile => profile.UserId == ownerUserId && profile.User.IsActive,
            cancellationToken);
        if (!hasActiveProfile)
        {
            return false;
        }

        if (viewerUserId == ownerUserId)
        {
            return true;
        }

        if (await userBlockRepository.IsBlockedAsync(viewerUserId, ownerUserId, cancellationToken))
        {
            return false;
        }

        var visibility = await userPrivacySettingsRepository.FindRelationshipListVisibilityAsync(
            ownerUserId, isFollowList, cancellationToken) ?? RelationshipListVisibility.PUBLIC;
        return visibility switch
        {
            RelationshipListVisibility.PUBLIC => true,
            RelationshipListVisibility.FRIENDS => await friendshipRepository.AnyAsync(
                UserPair.MatchesFriendship(UserPair.Create(viewerUserId, ownerUserId)), cancellationToken),
            _ => false
        };
    }
}
