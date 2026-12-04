using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Friends.Common;

internal static class FriendsOperationErrors
{
    private const string SelfRelationshipErrorCode = "self_relationship_not_allowed";

    internal static readonly ErrorCode REQUEST_NOT_FOUND = new(
        "request_not_found", "The friend request was not found.", ApplicationErrorType.NOT_FOUND);

    internal static readonly ErrorCode USER_NOT_FOUND = new(
        "user_not_found", "The user was not found.", ApplicationErrorType.NOT_FOUND);

    internal static readonly ErrorCode USER_INELIGIBLE = new(
        "user_ineligible", "The user is not eligible for this relationship operation.", ApplicationErrorType.CONFLICT);

    internal static readonly ErrorCode NOTIFICATION_NOT_FOUND = new(
        "notification_not_found", "The notification was not found.", ApplicationErrorType.NOT_FOUND);

    internal static readonly ErrorCode FRIENDSHIP_NOT_FOUND = new(
        "friendship_not_found", "The friendship was not found.", ApplicationErrorType.NOT_FOUND);

    internal static readonly ErrorCode FORBIDDEN = new(
        ErrorCode.FORBIDDEN.Code, "You are not allowed to perform this operation.", ApplicationErrorType.FORBIDDEN);

    internal static readonly ErrorCode ALREADY_FRIENDS = new(
        "already_friends", "The users are already friends.", ApplicationErrorType.CONFLICT);

    internal static readonly ErrorCode PENDING_REQUEST_EXISTS = new(
        "pending_request_exists", "A pending friend request already exists.", ApplicationErrorType.CONFLICT);

    internal static readonly ErrorCode RELATIONSHIP_BLOCKED = new(
        "relationship_unavailable", "This relationship operation is unavailable.", ApplicationErrorType.CONFLICT);

    internal static readonly ErrorCode FRIEND_REQUEST_RESTRICTED = new(
        "friend_request_restricted", "This user only accepts requests from friends of friends.", ApplicationErrorType.FORBIDDEN);

    internal static readonly ErrorCode REQUEST_NOT_PENDING = new(
        "request_not_pending", "The friend request is no longer pending.", ApplicationErrorType.CONFLICT);

    internal static readonly ErrorCode SELF_FRIEND_REQUEST_NOT_ALLOWED = SelfError("send a friend request to");

    internal static readonly ErrorCode SELF_UNFRIEND_NOT_ALLOWED = SelfError("unfriend");

    internal static readonly ErrorCode SELF_MUTUAL_FRIENDS_NOT_ALLOWED = new(
        SelfRelationshipErrorCode,
        "Không thể xem danh sách bạn chung với chính mình.",
        ApplicationErrorType.VALIDATION);

    internal static ErrorCode SelfError(string operation) => new(
        SelfRelationshipErrorCode,
        $"A user cannot {operation} themselves.",
        ApplicationErrorType.VALIDATION);
}
