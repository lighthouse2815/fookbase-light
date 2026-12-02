using Fookbase.Api.Modules.Notifications.DTOs.Responses;
using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Shared.Common;
using Riok.Mapperly.Abstractions;

namespace Fookbase.Api.Modules.Notifications.Mappers;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class NotificationsMapper
{
    [MapperIgnoreTarget(nameof(NotificationResponse.Announcement))]
    internal static partial NotificationResponse ToNotificationResponse(
        Notification notification, string? actorUsername, string? actorDisplayName, Guid? parentEntityId,
        string? actorAvatarUrl, string? pageUsername);

    private static string MapType(NotificationType value) => value.ToApiName();

    private static string? MapEntityType(NotificationEntityType? value) => value?.ToApiName();
}
