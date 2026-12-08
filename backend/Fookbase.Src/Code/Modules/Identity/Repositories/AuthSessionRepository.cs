using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class AuthSessionRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, AuthSession>(fookbaseDbContextProvider)
{
    private readonly FookbaseDbContext dbContext = fookbaseDbContextProvider.Context;

    internal Task<int> CountAuthSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        QueryActiveSessions(userId, now).CountAsync(cancellationToken);

    internal Task<bool> IsAdminSessionActiveAsync(
        Guid userId,
        Guid sessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        (from session in QueryActiveSessions(userId, now)
         join user in dbContext.Users on session.UserId equals user.Id
         join membership in dbContext.UserRoles on user.Id equals membership.UserId
         join role in dbContext.Roles on membership.RoleId equals role.Id
         where session.Id == sessionId && user.IsActive && role.Name == IdentityModuleConstants.Roles.Admin
         select session.Id).AnyAsync(cancellationToken);

    internal Task<List<AuthSessionResponse>> LoadActiveSessionsAsync(
        Guid userId,
        DateTimeOffset now,
        Guid? currentSessionId,
        CancellationToken cancellationToken) =>
        QueryActiveSessions(userId, now)
            .AsNoTracking()
            .OrderByDescending(session => session.LastSeenAtUtc)
            .Select(session => new AuthSessionResponse(
                session.Id, session.UserAgent, session.CreatedAtUtc, session.LastSeenAtUtc,
                session.ExpiresAtUtc, session.Id == currentSessionId))
            .ToListAsync(cancellationToken);

    private IQueryable<AuthSession> QueryActiveSessions(Guid userId, DateTimeOffset now) =>
        dbContext.AuthSessions.Where(session =>
            session.UserId == userId && session.RevokedAtUtc == null && session.ExpiresAtUtc > now);
}
