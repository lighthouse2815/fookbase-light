using Fookbase.Api.Modules.AdminAudit.Entities;
using Fookbase.Api.Shared.Common;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.AdminAudit.Repositories;

public sealed class AdminAuditRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, AdminAuditEntry>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<List<AdminAuditEntry>> ListAsync(
        string? search,
        string? outcome,
        TimestampCursor? cursor,
        int limit,
        CancellationToken cancellationToken)
    {
        var entries = dbContext.AdminAuditEntries.AsNoTracking();
        if (search?.Trim() is { Length: > 0 } query)
        {
            var term = query.ToLowerInvariant();
            if (Guid.TryParse(query, out var id))
            {
                entries = entries.Where(entry => entry.ActorUserId == id || entry.TargetId == id || entry.RequestId == term);
            }
            else
            {
                var actor = term.TrimStart('@');
                entries = entries.Where(entry =>
                    (entry.ActorUsername != null && actor.Length > 0 && entry.ActorUsername.ToLower().Contains(actor)) ||
                    entry.Operation.ToLower().Contains(term) || entry.RequestId == query);
            }
        }

        entries = outcome switch
        {
            "succeeded" => entries.Where(entry => entry.StatusCode >= 200 && entry.StatusCode < 300),
            "failed" => entries.Where(entry => entry.StatusCode < 200 || entry.StatusCode >= 300),
            "pending" => entries.Where(entry => entry.StatusCode == null),
            _ => entries,
        };

        if (cursor is not null)
        {
            entries = entries.Where(entry => entry.CreatedAtUtc < cursor.CreatedAtUtc ||
                (entry.CreatedAtUtc == cursor.CreatedAtUtc && entry.Id.CompareTo(cursor.Id) < 0));
        }

        return entries.OrderByDescending(entry => entry.CreatedAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    internal Task<int> SetStatusAsync(Guid id, int statusCode) =>
        dbContext.AdminAuditEntries.Where(entry => entry.Id == id)
            .ExecuteUpdateAsync(update => update.SetProperty(entry => entry.StatusCode, (int?)statusCode));
}
