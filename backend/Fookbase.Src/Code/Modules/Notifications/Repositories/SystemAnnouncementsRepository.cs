using Fookbase.Api.Modules.Notifications.Domain.Enums;
using Fookbase.Api.Modules.Notifications.Entities;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Notifications.Repositories;

public sealed class SystemAnnouncementsRepository(FookbaseDbContext dbContext)
{
    internal Task<List<SystemAnnouncement>> ListAsync(
        TimestampCursor? cursor, int limit, CancellationToken cancellationToken)
    {
        var query = dbContext.SystemAnnouncements.AsNoTracking();
        if (cursor is not null)
        {
            query = query.Where(announcement => announcement.CreatedAtUtc < cursor.CreatedAtUtc ||
                (announcement.CreatedAtUtc == cursor.CreatedAtUtc && announcement.Id.CompareTo(cursor.Id) < 0));
        }

        return query.OrderByDescending(announcement => announcement.CreatedAtUtc)
            .ThenByDescending(announcement => announcement.Id)
            .Take(limit).ToListAsync(cancellationToken);
    }

    internal Task<SystemAnnouncement> GetAsync(Guid id, CancellationToken cancellationToken) =>
        dbContext.SystemAnnouncements.AsNoTracking().SingleAsync(item => item.Id == id, cancellationToken);

    internal Task<Dictionary<Guid, SystemAnnouncement>> LoadAsync(
        Guid[] ids, CancellationToken cancellationToken) =>
        dbContext.SystemAnnouncements.AsNoTracking().Where(item => ids.Contains(item.Id))
            .ToDictionaryAsync(item => item.Id, cancellationToken);

    internal IAsyncEnumerable<Notification> QueryRecipients(Guid id) =>
        dbContext.Notifications.AsNoTracking()
            .Where(item => item.EntityType == NotificationEntityType.SYSTEM_ANNOUNCEMENT && item.EntityId == id)
            .AsAsyncEnumerable();

    // Publish the announcement and all inbox rows atomically. A retry with the same ID adds no rows.
    internal Task<int> InsertWithRecipientsAsync(
        Guid id, Guid senderId, string? senderUsername, string title, string body,
        DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync($"""
            WITH recipients AS MATERIALIZED (
                SELECT account."Id"
                FROM "AspNetUsers" AS account
                LEFT JOIN "UserModerationStates" AS moderation ON moderation."UserId" = account."Id"
                WHERE account."IsActive" AND moderation."DisabledAtUtc" IS NULL
                    AND (moderation."SuspendedUntilUtc" IS NULL OR moderation."SuspendedUntilUtc" <= {now})
            ), announcement AS (
                INSERT INTO "SystemAnnouncements"
                    ("Id", "Title", "Body", "SenderUserId", "SenderUsername", "RecipientCount", "CreatedAtUtc")
                SELECT {id}, {title}, {body}, {senderId}, {senderUsername}, count(*)::integer, {now}
                FROM recipients
                ON CONFLICT ("Id") DO NOTHING
                RETURNING "Id"
            )
            INSERT INTO "Notifications"
                ("Id", "RecipientUserId", "Type", "EntityType", "EntityId", "IsRead", "CreatedAtUtc")
            SELECT gen_random_uuid(), recipients."Id", {(int)NotificationType.SYSTEM_ANNOUNCEMENT},
                {(int)NotificationEntityType.SYSTEM_ANNOUNCEMENT}, announcement."Id", false, {now}
            FROM recipients CROSS JOIN announcement
            """, cancellationToken);
}
