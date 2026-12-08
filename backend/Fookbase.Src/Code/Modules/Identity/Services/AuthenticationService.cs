using Fookbase.Api.Modules.Identity.Mappers;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class AuthenticationService(
    UserManager<User> userManager,
    UserRepository userRepository,
    RefreshTokenRepository refreshTokenRepository,
    AuthSessionService authSessionService,
    TwoFactorLoginChallengeRepository twoFactorLoginChallengeRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    JwtTokenService jwtTokenService)
{
    public async Task<LoginResponse> LoginAsync(
        LoginRequest request,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var identifier = request.Identifier.Trim();

        var user = EmailOrPhoneNumberAttribute.IsValidIdentifier(identifier)
            ? await userRepository.FindByIdentifierAsync(ContactIdentifier.Parse(identifier), cancellationToken)
            : null;

        user ??= await userManager.FindByNameAsync(identifier);

        return await CompleteLoginAsync(
            user,
            userAgent,
            cancellationToken,
            passwordLogin: request);
    }

    public async Task<AuthenticationResponse> RefreshAsync(
        RefreshRequest request,
        string? cookieRefreshToken,
        CancellationToken cancellationToken = default)
    {
        var refreshToken = string.IsNullOrWhiteSpace(request.RefreshToken)
            ? cookieRefreshToken
            : request.RefreshToken;

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        var tokenHash = jwtTokenService.HashRefreshToken(refreshToken);
        var currentToken = await refreshTokenRepository.FindByHashAsync(tokenHash, cancellationToken);

        var now = DateTimeOffset.UtcNow;

        if (currentToken is null || !currentToken.IsActiveAt(now))
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        var user = await userManager.FindByIdAsync(currentToken.UserId.ToString());

        if (user is null || !user.IsActive || user.IsRestrictedByModerationAt(DateTimeOffset.UtcNow))
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        var session = await authSessionService.FindActiveSessionAsync(
            user.Id,
            currentToken.SessionId,
            now,
            cancellationToken)
            ?? throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);

        var replacement = jwtTokenService.CreateRefreshToken(
            user.Id,
            session.Id,
            now);

        var rotated = await RotateRefreshTokenAsync(
            currentToken.Id,
            replacement.RefreshToken,
            now,
            cancellationToken);

        if (!rotated)
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        await authSessionService.UpdateLastSeenAsync(
            session,
            now,
            cancellationToken);

        var roles = await GetRolesAsync(user);

        return BuildResponse(
            user,
            roles,
            jwtTokenService.CreateAccessToken(user, roles, now, session.Id),
            replacement);
    }

    public async Task LogoutAsync(
        Guid userId,
        LogoutRequest request,
        string? cookieRefreshToken,
        CancellationToken cancellationToken = default)
    {
        var refreshToken = string.IsNullOrWhiteSpace(request.RefreshToken)
            ? cookieRefreshToken
            : request.RefreshToken;

        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        var now = DateTimeOffset.UtcNow;
        var tokenHash = jwtTokenService.HashRefreshToken(refreshToken);
        var currentToken = await refreshTokenRepository.FindByHashForUserAsync(tokenHash, userId, cancellationToken);
        if (currentToken is null)
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        await authSessionService.RevokeSessionAsync(
            userId,
            currentToken.SessionId,
            now,
            cancellationToken);
    }

    internal async Task<LoginResponse> CompleteLoginAsync(
        User? candidate,
        string? userAgent,
        CancellationToken cancellationToken,
        LoginRequest? passwordLogin = null,
        string? pendingExternalProvider = null,
        string? pendingExternalProviderKey = null)
    {
        var user = await ValidateLoginUserAsync(candidate);

        if (passwordLogin is not null)
        {
            if (!await userManager.CheckPasswordAsync(user, passwordLogin.Password))
            {
                await userManager.AccessFailedAsync(user);
                throw new BusinessException(ErrorCode.INVALID_CREDENTIALS);
            }

            await userManager.ResetAccessFailedCountAsync(user);
        }

        var now = DateTimeOffset.UtcNow;

        if (!user.TwoFactorEnabled)
        {
            return await IssueSessionAsync(
                user,
                userAgent,
                cancellationToken,
                issuedAt: now);
        }

        var challenge = new TwoFactorLoginChallenge(
            user.Id,
            now,
            pendingExternalProvider,
            pendingExternalProviderKey);

        await twoFactorLoginChallengeRepository.InsertAsync(
            challenge,
            autoSave: true,
            cancellationToken: cancellationToken);

        return TwoFactorLoginChallengeMapper.ToTwoFactorResponse(challenge);
    }

    internal async Task<User> ValidateLoginUserAsync(User? user)
    {
        if (user is null)
        {
            throw new BusinessException(ErrorCode.INVALID_CREDENTIALS);
        }

        if (!user.IsActive)
        {
            throw new BusinessException(ErrorCode.ACCOUNT_INACTIVE);
        }

        if (await userManager.IsLockedOutAsync(user))
        {
            throw new BusinessException(ErrorCode.ACCOUNT_LOCKED_OUT);
        }

        if (user.IsRestrictedByModerationAt(DateTimeOffset.UtcNow))
        {
            throw new BusinessException(ErrorCode.ACCOUNT_MODERATION_RESTRICTED);
        }

        return user;
    }

    public async Task<AuthenticationResponse> IssueSessionAsync(
        User user,
        string? userAgent,
        CancellationToken cancellationToken = default,
        DateTimeOffset? issuedAt = null)
    {
        var sessionIssuedAt = issuedAt ?? DateTimeOffset.UtcNow;

        var roles = await GetRolesAsync(user);

        var (accessToken, refreshToken) = await authSessionService.CreateSessionAsync(
            user,
            roles,
            sessionIssuedAt,
            userAgent,
            cancellationToken);

        return BuildResponse(user, roles, accessToken, refreshToken);
    }

    private static AuthenticationResponse BuildResponse(
        User user,
        IReadOnlyList<string> roles,
        AccessTokenResult accessToken,
        RefreshTokenResult refreshToken) =>
        AuthenticationMapper.ToAuthenticationResponse(
            accessToken,
            UserAccountMapper.ToUserResponse(user, roles),
            refreshToken.RawToken,
            refreshToken.RefreshToken.ExpiresAt);

    internal async Task<IReadOnlyList<string>> GetRolesAsync(User user) =>
        (await userManager.GetRolesAsync(user))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private async Task<bool> RotateRefreshTokenAsync(
        Guid currentTokenId,
        RefreshToken replacement,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);

        await refreshTokenRepository.InsertAsync(
            replacement,
            cancellationToken: cancellationToken);

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        var updatedRows = await (await refreshTokenRepository.GetQueryableAsync())
            .Where(token => token.Id == currentTokenId && token.RevokedAt == null && token.ExpiresAt > revokedAt)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(token => token.RevokedAt, revokedAt)
                .SetProperty(token => token.ReplacedByTokenId, replacement.Id), cancellationToken);

        if (updatedRows != 1)
        {
            await transaction.RollbackAsync(cancellationToken);
            refreshTokenRepository.DetachRefreshToken(replacement);
            return false;
        }

        await transaction.CommitAsync(cancellationToken);

        return true;
    }
}
