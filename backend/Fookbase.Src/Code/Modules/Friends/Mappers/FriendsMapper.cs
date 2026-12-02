using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Friends.Domain.Enums;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Friends.Repositories;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Users.Common;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Friends.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class FriendsMapper
{
    internal static partial FriendRequestResponse ToRequestResponse(FriendRequest request);

    [MapProperty(nameof(Friendship.CreatedAtUtc), nameof(FriendResponse.FriendsSinceUtc))]
    internal static partial FriendResponse ToFriendResponse(Friendship friendship, Guid userId);

    internal static FriendNotificationResponse ToNotificationResponse(Notification notification) =>
        MapNotification(notification, notification.ActorUserId!.Value, notification.EntityId!.Value);

    private static partial FriendNotificationResponse MapNotification(Notification notification, Guid actorUserId, Guid friendRequestId);

    [MapProperty(nameof(FriendsRepository.FollowRow.Username), nameof(UserFollowResponse.Username), Use = nameof(ProfileHandle))]
    [MapPropertyFromSource(nameof(UserFollowResponse.AvatarUrl), Use = nameof(FollowAvatarUrl))]
    internal static partial UserFollowResponse ToFollowResponse(FriendsRepository.FollowRow follow);

    internal static FriendSuggestionResponse ToSuggestionResponse(FriendSuggestionsRepository.SuggestionRow suggestion) =>
        MapSuggestion(suggestion, MapSuggestionProfile(suggestion), relationshipStatus: "none");

    private static partial FriendSuggestionResponse MapSuggestion(
        FriendSuggestionsRepository.SuggestionRow suggestion, FriendSuggestionProfileResponse profile, string relationshipStatus);

    [MapProperty(nameof(FriendSuggestionsRepository.SuggestionRow.Username), nameof(FriendSuggestionProfileResponse.Username), Use = nameof(ProfileHandle))]
    [MapPropertyFromSource(nameof(FriendSuggestionProfileResponse.AvatarUrl), Use = nameof(SuggestionAvatarUrl))]
    private static partial FriendSuggestionProfileResponse MapSuggestionProfile(FriendSuggestionsRepository.SuggestionRow suggestion);

    private static string? FollowAvatarUrl(FriendsRepository.FollowRow follow) =>
        UserProfileRoutes.AvatarUrl(follow.UserId, follow.AvatarMediaId);

    private static string? SuggestionAvatarUrl(FriendSuggestionsRepository.SuggestionRow suggestion) =>
        UserProfileRoutes.AvatarUrl(suggestion.UserId, suggestion.AvatarMediaId);

    private static string ProfileHandle(string? username) => PublicProfileHandle.From(username);

    private static string MapStatus(FriendRequestStatus value) => value.ToString().ToLowerInvariant();

    private static string MapNotificationType(NotificationType value) =>
        value == NotificationType.FRIEND_REQUEST_RECEIVED ? "friend_request" : "friend_accepted";
}
