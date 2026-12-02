using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class IdentityRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, RefreshToken>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<int> CountAuthSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.AuthSessions.CountAsync(session => session.UserId == userId && session.RevokedAtUtc == null && session.ExpiresAtUtc > now, cancellationToken);

    internal Task<bool> IsAdminSessionActiveAsync(
        Guid userId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken) =>
        (from session in dbContext.AuthSessions
         join user in dbContext.Users on session.UserId equals user.Id
         join membership in dbContext.UserRoles on user.Id equals membership.UserId
         join role in dbContext.Roles on membership.RoleId equals role.Id
         where session.Id == sessionId && session.UserId == userId && session.RevokedAtUtc == null &&
               session.ExpiresAtUtc > now && user.IsActive && role.Name == IdentityModuleConstants.Roles.Admin
         select session.Id).AnyAsync(cancellationToken);

    internal Task<int> RevokeAllRefreshTokensAsync(
        Guid userId,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken) =>
        dbContext.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAt == null && token.ExpiresAt > revokedAt)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(token => token.RevokedAt, revokedAt),
                cancellationToken);

    internal Task<TwoFactorLoginChallenge?> FindTwoFactorChallengeForUpdateAsync(
        Guid challengeId,
        CancellationToken cancellationToken) =>
        dbContext.TwoFactorLoginChallenges.SingleOrDefaultAsync(item => item.Id == challengeId, cancellationToken);

    internal Task<RefreshToken?> FindRefreshTokenAsync(string tokenHash, CancellationToken cancellationToken) =>
        dbContext.RefreshTokens
            .AsNoTracking()
            .SingleOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);

    internal Task<int> ReplaceRefreshTokenAsync(
        Guid currentTokenId,
        DateTimeOffset revokedAt,
        RefreshToken replacement,
        CancellationToken cancellationToken) =>
        dbContext.RefreshTokens
            .Where(token => token.Id == currentTokenId && token.RevokedAt == null && token.ExpiresAt > revokedAt)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.RevokedAt, revokedAt)
                .SetProperty(token => token.ReplacedByTokenId, replacement.Id), cancellationToken);

    internal Task<List<AuthSessionResponse>> LoadOtherActiveSessionsAsync(
        Guid userId,
        DateTimeOffset now,
        Guid? currentSessionId,
        CancellationToken cancellationToken) =>
        dbContext.AuthSessions.AsNoTracking()
            .Where(session => session.UserId == userId && session.RevokedAtUtc == null && session.ExpiresAtUtc > now)
            .OrderByDescending(session => session.LastSeenAtUtc)
            .Select(session => new AuthSessionResponse(session.Id, session.UserAgent, session.CreatedAtUtc,
                session.LastSeenAtUtc, session.ExpiresAtUtc, session.Id == currentSessionId))
            .ToListAsync(cancellationToken);

    internal Task<AuthSession?> FindUserSessionForUpdateAsync(
        Guid sessionId,
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.AuthSessions.SingleOrDefaultAsync(
            item => item.Id == sessionId && item.UserId == userId, cancellationToken);

    internal Task<int> RevokeSessionRefreshTokensAsync(
        Guid sessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.Where(token => token.SessionId == sessionId && token.RevokedAt == null && token.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);

    internal Task<List<Guid>> LoadOtherActiveSessionIdsAsync(
        Guid userId,
        DateTimeOffset now,
        Guid? currentSessionId,
        CancellationToken cancellationToken) =>
        dbContext.AuthSessions
            .Where(session => session.UserId == userId && session.RevokedAtUtc == null && session.ExpiresAtUtc > now &&
                              (currentSessionId == null || session.Id != currentSessionId))
            .Select(session => session.Id)
            .ToListAsync(cancellationToken);

    internal Task<int> RevokeSessionsAsync(List<Guid> sessionIds, DateTimeOffset now, CancellationToken cancellationToken) =>
        dbContext.AuthSessions.Where(session => sessionIds.Contains(session.Id))
            .ExecuteUpdateAsync(setters => setters.SetProperty(session => session.RevokedAtUtc, now), cancellationToken);

    internal Task<int> RevokeSessionsRefreshTokensAsync(
        List<Guid> sessionIds,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.Where(token => sessionIds.Contains(token.SessionId) && token.RevokedAt == null && token.ExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters.SetProperty(token => token.RevokedAt, now), cancellationToken);

    internal void AddTwoFactorLoginChallenge(TwoFactorLoginChallenge item) =>
        dbContext.TwoFactorLoginChallenges.Add(item);

    internal void AddAuthSession(AuthSession item) =>
        dbContext.AuthSessions.Add(item);

    internal Task<ExternalLoginTicket?> FindCompletionTicketAsync(
        string hash,
        string client,
        ExternalLoginTicketPurpose purpose,
        CancellationToken cancellationToken) =>
        dbContext.ExternalLoginTickets.AsNoTracking().SingleOrDefaultAsync(
            item => item.CodeHash == hash && item.Client == client && item.Purpose == purpose,
            cancellationToken);

    internal Task<int> TryConsumeCompletionTicketAsync(
        ExternalLoginTicket completion,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.ExternalLoginTickets
            .Where(item => item.Id == completion.Id && item.ConsumedAtUtc == null && item.ExpiresAtUtc > now)
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(item => item.ConsumedAtUtc, now),
                cancellationToken);

    internal void AddExternalLoginTicket(ExternalLoginTicket item) =>
        dbContext.ExternalLoginTickets.Add(item);

    internal void DetachRefreshToken(RefreshToken token) =>
        dbContext.Entry(token).State = EntityState.Detached;

    internal Task<AuthSession?> FindSessionForUpdateAsync(Guid sessionId, CancellationToken cancellationToken) =>
        dbContext.AuthSessions.SingleOrDefaultAsync(session => session.Id == sessionId, cancellationToken);

    internal Task<RefreshToken?> FindUserRefreshTokenAsync(Guid userId, string tokenHash, CancellationToken cancellationToken) =>
        dbContext.RefreshTokens.AsNoTracking().SingleOrDefaultAsync(
            token => token.TokenHash == tokenHash && token.UserId == userId, cancellationToken);

    internal Task<User?> FindUserByPhoneAsync(string phoneNumber, CancellationToken cancellationToken) =>
        dbContext.Users.SingleOrDefaultAsync(user => user.PhoneNumber == phoneNumber, cancellationToken);
}
