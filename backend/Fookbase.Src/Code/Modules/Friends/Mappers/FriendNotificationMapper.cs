using Fookbase.Api.Modules.Friends.DTOs.Responses;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Friends.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class FriendNotificationMapper
{
    internal static FriendNotificationResponse ToNotificationResponse(Notification notification) =>
        MapNotification(notification, notification.ActorUserId!.Value, notification.EntityId!.Value);

    private static partial FriendNotificationResponse MapNotification(
        Notification notification, Guid actorUserId, Guid friendRequestId);

    private static string MapNotificationType(NotificationType value) =>
        value == NotificationType.FRIEND_REQUEST_RECEIVED ? "friend_request" : "friend_accepted";
}
