namespace Fookbase.Api.Modules.Notifications.DTOs.Responses;

public sealed record SystemAnnouncementResponse(
    Guid Id,
    string Title,
    string Body,
    Guid SenderUserId,
    string? SenderUsername,
    int RecipientCount,
    DateTimeOffset CreatedAtUtc);

public sealed record SystemAnnouncementPageResponse(
    IReadOnlyList<SystemAnnouncementResponse> Items, string? NextCursor);

public sealed record NotificationAnnouncementResponse(string Title, string Body);
