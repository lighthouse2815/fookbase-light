using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Modules.Notifications.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Notifications.Services;

public sealed class NotificationVisibilityService(NotificationsRepository repository, TimeProvider timeProvider)
{
    internal IQueryable<Notification> VisibleNotifications(Guid recipientUserId) =>
        repository.QueryVisibleNotifications(recipientUserId, timeProvider.GetUtcNow());

    internal IQueryable<Notification> VisibleFriendRequestNotifications(Guid recipientUserId) =>
        repository.QueryVisibleFriendRequestNotifications(recipientUserId);

    internal Task<bool> CanSurfaceAsync(Notification notification, CancellationToken cancellationToken) =>
        VisibleNotifications(notification.RecipientUserId).AnyAsync(item => item.Id == notification.Id, cancellationToken);
}
