using Fookbase.Api.Modules.Friends.Domain.ValueObjects;
using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Friends.Services;

public sealed class RelationshipQueryService(FriendsRepository repository)
{
    public async Task<ApplicationResult<RelationshipStatusResponse>> GetStatusAsync(
        Guid actorUserId,
        Guid otherUserId,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == otherUserId)
        {
            return ApplicationResult<RelationshipStatusResponse>.Success(
                new RelationshipStatusResponse(otherUserId, "self"));
        }

        var pair = UserPair.Create(actorUserId, otherUserId);
        if (await repository.IsBlockedAsync(actorUserId, otherUserId, cancellationToken))
        {
            return ApplicationResult<RelationshipStatusResponse>.Success(
                new RelationshipStatusResponse(otherUserId, "blocked"));
        }

        if (await repository.FriendshipExistsAsync(pair, cancellationToken))
        {
            return ApplicationResult<RelationshipStatusResponse>.Success(
                new RelationshipStatusResponse(otherUserId, "friends"));
        }

        var pendingRequest = await repository.FindPendingRequestAsync(pair, cancellationToken);
        if (pendingRequest is null)
        {
            return ApplicationResult<RelationshipStatusResponse>.Success(
                new RelationshipStatusResponse(otherUserId, "none"));
        }

        var status = pendingRequest.SenderUserId == actorUserId
            ? "request_sent"
            : "request_received";
        return ApplicationResult<RelationshipStatusResponse>.Success(
            new RelationshipStatusResponse(otherUserId, status, pendingRequest.Id));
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

        var pendingRequests = await repository.QueryPendingRequests(actorUserId, relationshipUserIds)
            .Select(request => new { request.Id, request.SenderUserId, request.ReceiverUserId })
            .ToListAsync(cancellationToken);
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

        var friendUserIds = await repository.LoadFriendUserIdsAsync(actorUserId, relationshipUserIds, cancellationToken);
        foreach (var friendUserId in friendUserIds)
        {
            statuses[friendUserId] = new RelationshipStatusResponse(friendUserId, "friends");
        }

        var blockedUserIds = await repository.LoadBlockedUserIdsAsync(actorUserId, relationshipUserIds, cancellationToken);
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
        var friendUserIds = await repository.LoadAllFriendUserIdsAsync(userId, cancellationToken);
        var blockedUserIds = await repository.LoadAllBlockedUserIdsAsync(userId, cancellationToken);
        var followedUserIds = await repository.LoadFollowedUserIdsAsync(userId, cancellationToken);

        return new RelationshipAccessSnapshot(friendUserIds, blockedUserIds, followedUserIds);
    }
}
