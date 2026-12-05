using System.Linq.Expressions;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Entities;

namespace Fookbase.Api.Modules.Friends.Common;

internal static class UserPair
{
    internal static (Guid UserId1, Guid UserId2) Create(Guid firstUserId, Guid secondUserId)
    {
        if (firstUserId == secondUserId)
        {
            throw new ArgumentException("Mối quan hệ phải có hai người dùng khác nhau.");
        }

        return firstUserId.CompareTo(secondUserId) < 0
            ? (firstUserId, secondUserId)
            : (secondUserId, firstUserId);
    }

    internal static Expression<Func<Friendship, bool>> MatchesFriendship((Guid UserId1, Guid UserId2) pair) =>
        friendship => friendship.User1Id == pair.UserId1 && friendship.User2Id == pair.UserId2;

    internal static Expression<Func<UserFollow, bool>> MatchesFollowsBetweenUsers(Guid firstUserId, Guid secondUserId) =>
        follow => (follow.FollowerUserId == firstUserId && follow.FollowingUserId == secondUserId) ||
                  (follow.FollowerUserId == secondUserId && follow.FollowingUserId == firstUserId);

    internal static Expression<Func<UserBlock, bool>> MatchesBlocksBetweenUsers(
        Guid firstUserId,
        Guid secondUserId) =>
        block => (block.BlockerUserId == firstUserId && block.BlockedUserId == secondUserId) ||
                 (block.BlockerUserId == secondUserId && block.BlockedUserId == firstUserId);

    internal static Expression<Func<FriendRequest, bool>> MatchesPendingFriendRequest((Guid UserId1, Guid UserId2) pair) =>
        request => request.UserId1 == pair.UserId1 &&
                   request.UserId2 == pair.UserId2 &&
                   request.Status == FriendRequestStatus.PENDING;

    internal static Expression<Func<FriendRequest, bool>> MatchesPendingFriendRequest(
        Guid actorUserId,
        Guid[] relationshipUserIds) =>
        request => request.Status == FriendRequestStatus.PENDING &&
                   ((request.SenderUserId == actorUserId && relationshipUserIds.Contains(request.ReceiverUserId)) ||
                    (request.ReceiverUserId == actorUserId && relationshipUserIds.Contains(request.SenderUserId)));
}
