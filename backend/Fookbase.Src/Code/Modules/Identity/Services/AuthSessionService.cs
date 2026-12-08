using System.Linq.Expressions;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class AuthSessionService(
    AuthSessionRepository authSessionRepository,
    RefreshTokenRepository refreshTokenRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    JwtTokenService jwtTokenService)
{
    internal async Task<(AccessTokenResult AccessToken, RefreshTokenResult RefreshToken)> CreateSessionAsync(
        User user,
        IReadOnlyList<string> roles,
        DateTimeOffset now,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var session = new AuthSession(
            user.Id,
            userAgent,
            now,
            now.AddDays(30));

        var accessToken = jwtTokenService.CreateAccessToken(
            user,
            roles,
            now,
            session.Id);

        var refreshToken = jwtTokenService.CreateRefreshToken(
            user.Id,
            session.Id,
            now);

        await authSessionRepository.InsertAsync(
            session,
            cancellationToken: cancellationToken);

        await refreshTokenRepository.InsertAsync(
            refreshToken.RefreshToken,
            autoSave: true,
            cancellationToken: cancellationToken);

        return (accessToken, refreshToken);
    }

    internal async Task<AuthSession?> FindActiveSessionAsync(
        Guid userId,
        Guid sessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var session = await FindForUserAsync(userId, sessionId, cancellationToken);

        return session?.IsActiveAt(now) == true ? session : null;
    }

    internal async Task UpdateLastSeenAsync(
        AuthSession session,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        session.Touch(now);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }

    internal Task<int> CountActiveSessionsAsync(
        Guid userId,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        authSessionRepository.CountAuthSessionsAsync(userId, now, cancellationToken);

    public Task<bool> IsAdminSessionActiveAsync(
        Guid userId,
        Guid sessionId,
        CancellationToken cancellationToken) =>
        authSessionRepository.IsAdminSessionActiveAsync(userId, sessionId, DateTimeOffset.UtcNow, cancellationToken);

    public async Task<IReadOnlyList<AuthSessionResponse>> GetSessionsAsync(
        Guid userId,
        Guid? currentSessionId,
        CancellationToken cancellationToken = default) =>
        await authSessionRepository.LoadActiveSessionsAsync(userId, DateTimeOffset.UtcNow, currentSessionId, cancellationToken);

    public async Task RevokeSessionAsync(
        Guid userId,
        Guid sessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var session = await FindForUserAsync(userId, sessionId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.SESSION_NOT_FOUND);

        session.Revoke(now);

        await RevokeSessionsRefreshTokensAsync([sessionId], now, cancellationToken);
    }

    public async Task RevokeOtherSessionsAsync(
        Guid userId,
        Guid? currentSessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var sessions = await RevokeActiveSessionsAsync(userId, currentSessionId, now, cancellationToken);
        if (sessions.Count == 0) return;

        var sessionIds = sessions.Select(session => session.Id).ToList();
        await RevokeSessionsRefreshTokensAsync(sessionIds, now, cancellationToken);
    }

    internal async Task RevokeAllSessionsAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await RevokeActiveSessionsAsync(userId, null, now, cancellationToken);
        await RevokeAllRefreshTokensAsync(userId, now, cancellationToken);
    }

    internal Task RevokeAllRefreshTokensAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken) =>
        RevokeRefreshTokensAsync(token => token.UserId == userId, now, cancellationToken);

    private Task<AuthSession?> FindForUserAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken) =>
        authSessionRepository.FindAsync(
            session => session.Id == sessionId && session.UserId == userId,
            includeDetails: false,
            cancellationToken: cancellationToken);

    private async Task<List<AuthSession>> RevokeActiveSessionsAsync(
        Guid userId,
        Guid? currentSessionId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var sessions = await authSessionRepository.GetListAsync(
            session => session.UserId == userId && session.RevokedAtUtc == null && session.ExpiresAtUtc > now &&
                (currentSessionId == null || session.Id != currentSessionId),
            cancellationToken: cancellationToken);

        foreach (var session in sessions)
        {
            session.Revoke(now);
        }

        return sessions;
    }

    private Task RevokeSessionsRefreshTokensAsync(
        List<Guid> sessionIds,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        RevokeRefreshTokensAsync(token => sessionIds.Contains(token.SessionId), now, cancellationToken);

    private async Task RevokeRefreshTokensAsync(
        Expression<Func<RefreshToken, bool>> filter,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var tokens = await (await refreshTokenRepository.GetQueryableAsync())
            .Where(filter)
            .Where(token => token.RevokedAt == null && token.ExpiresAt > now)
            .ToListAsync(cancellationToken);

        foreach (var token in tokens)
        {
            token.Revoke(now, token.ReplacedByTokenId);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
    }
}
