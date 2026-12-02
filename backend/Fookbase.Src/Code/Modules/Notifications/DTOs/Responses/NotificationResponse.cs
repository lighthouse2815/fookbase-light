using System.Text.Json.Serialization;

namespace Fookbase.Api.Modules.Notifications.DTOs.Responses;

public sealed record NotificationResponse(
    Guid Id,
    Guid RecipientUserId,
    Guid? ActorUserId,
    string? ActorUsername,
    string? ActorDisplayName,
    string Type,
    string? EntityType,
    Guid? EntityId,
    Guid? ParentEntityId,
    bool IsRead,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? ReadAtUtc,
    string? ActorAvatarUrl = null,
    string? PageUsername = null)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public NotificationAnnouncementResponse? Announcement { get; init; }
}
