using Fookbase.Api.Modules.Identity.Mappers;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Modules.Admin.Services;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class AuthenticationService(
    UserManager<User> userManager,
    IdentityRepository repository,
    FookbaseUnitOfWork unitOfWork,
    JwtTokenService tokenService,
    AccountModerationService accountModerationService,
    TimeProvider timeProvider)
{
    internal async Task<IdentityResult> CreateUserWithDefaultRoleAsync(User user)
    {
        var result = await userManager.CreateAsync(user);
        return result.Succeeded
            ? await userManager.AddToRoleAsync(user, IdentityModuleConstants.Roles.User)
            : result;
    }

    public async Task<object> LoginAsync(
        LoginRequest request,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var identifier = request.Identifier!.Trim();
        var user = EmailOrPhoneNumberAttribute.IsValidIdentifier(identifier)
            ? await FindByIdentifierAsync(ContactIdentifier.Parse(identifier), cancellationToken)
            : null;
        user ??= await userManager.FindByNameAsync(identifier);

        if (user is null || !user.IsActive || await userManager.IsLockedOutAsync(user) ||
            await accountModerationService.IsUnavailableAsync(user.Id, cancellationToken))
        {
            throw new BusinessException(ErrorCode.INVALID_CREDENTIALS);
        }

        if (!await userManager.CheckPasswordAsync(user, request.Password!))
        {
            await userManager.AccessFailedAsync(user);
            throw new BusinessException(ErrorCode.INVALID_CREDENTIALS);
        }

        await userManager.ResetAccessFailedCountAsync(user);

        return await CompleteLoginAsync(user, userAgent, cancellationToken);
    }

    public async Task<object> CompleteExternalLoginAsync(
        User user,
        string? userAgent,
        string? pendingExternalProvider = null,
        string? pendingExternalProviderKey = null,
        CancellationToken cancellationToken = default)
    {
        if (!user.IsActive || await userManager.IsLockedOutAsync(user) ||
            await accountModerationService.IsUnavailableAsync(user.Id, cancellationToken))
        {
            throw new BusinessException(ErrorCode.INVALID_EXTERNAL_LOGIN);
        }

        return await CompleteLoginAsync(
            user, userAgent, cancellationToken, pendingExternalProvider, pendingExternalProviderKey);
    }

    public Task<AuthenticationResponse> IssueSessionAsync(
        User user,
        string? userAgent,
        CancellationToken cancellationToken = default) =>
        IssueSessionAsync(user, timeProvider.GetUtcNow(), userAgent, cancellationToken);

    public async Task<AuthenticationResponse> VerifyTwoFactorAsync(TwoFactorVerifyRequest request,
        string? userAgent, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Challenge) || string.IsNullOrWhiteSpace(request.Code) ||
            !Guid.TryParseExact(request.Challenge, "N", out var challengeId))
            throw new BusinessException(ErrorCode.INVALID_TWO_FACTOR_CHALLENGE);
        var now = timeProvider.GetUtcNow();
        var challenge = await repository.FindTwoFactorChallengeForUpdateAsync(challengeId, cancellationToken);
        if (challenge is null || !challenge.IsUsableAt(now))
            throw new BusinessException(ErrorCode.INVALID_TWO_FACTOR_CHALLENGE);
        var user = await userManager.FindByIdAsync(challenge.UserId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled ||
            await accountModerationService.IsUnavailableAsync(user.Id, cancellationToken))
            throw new BusinessException(ErrorCode.INVALID_TWO_FACTOR_CHALLENGE);
        var recoveryCode = request.Code.Trim();
        var valid = await VerifyAuthenticatorCodeAsync(user, recoveryCode) ||
            (await userManager.RedeemTwoFactorRecoveryCodeAsync(user, recoveryCode)).Succeeded;
        if (!valid)
            throw new BusinessException(ErrorCode.INVALID_TWO_FACTOR_CODE);

        if (challenge.PendingExternalProvider is not null && challenge.PendingExternalProviderKey is not null)
        {
            var addLogin = await userManager.AddLoginAsync(
                user,
                new UserLoginInfo(
                    challenge.PendingExternalProvider,
                    challenge.PendingExternalProviderKey,
                    challenge.PendingExternalProvider));
            if (!addLogin.Succeeded)
            {
                throw new BusinessException(ErrorCode.INVALID_TWO_FACTOR_CHALLENGE);
            }
        }

        challenge.Consume(now);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return await IssueSessionAsync(user, now, userAgent, cancellationToken);
    }

    public async Task<AuthenticationResponse> RefreshAsync(
        RefreshRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        var tokenHash = tokenService.HashRefreshToken(request.RefreshToken);
        var currentToken = await repository.FindRefreshTokenAsync(tokenHash, cancellationToken);
        var now = timeProvider.GetUtcNow();

        if (currentToken is null || !currentToken.IsActiveAt(now))
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        var user = await userManager.FindByIdAsync(currentToken.UserId.ToString());
        if (user is null || !user.IsActive || await accountModerationService.IsUnavailableAsync(user.Id, cancellationToken))
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        var session = await repository.FindSessionForUpdateAsync(currentToken.SessionId, cancellationToken);
        if (session is null || session.UserId != user.Id || !session.IsActiveAt(now))
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        var replacement = tokenService.CreateRefreshToken(user.Id, session.Id, now);
        var rotated = await RotateRefreshTokenAsync(
            currentToken.Id,
            replacement.RefreshToken,
            now,
            cancellationToken);

        if (!rotated)
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        session.Touch(now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var roles = await GetRolesAsync(user);
        return BuildResponse(user, roles, tokenService.CreateAccessToken(user, roles, now, session.Id), replacement);
    }

    public async Task LogoutAsync(
        Guid userId,
        LogoutRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        var now = timeProvider.GetUtcNow();
        var currentToken = await repository.FindUserRefreshTokenAsync(
            userId, tokenService.HashRefreshToken(request.RefreshToken), cancellationToken);
        if (currentToken is null)
        {
            throw new BusinessException(ErrorCode.INVALID_REFRESH_TOKEN);
        }

        await RevokeSessionAsync(userId, currentToken.SessionId, now, cancellationToken);
    }

    public async Task<AuthenticatedUserResponse> GetCurrentUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await GetActiveUserAsync(userId);

        return IdentityMapper.ToUserResponse(user, await GetRolesAsync(user));
    }

    internal async Task<bool> VerifyAuthenticatorCodeAsync(User user, string? code) =>
        !string.IsNullOrWhiteSpace(code) && await userManager.VerifyTwoFactorTokenAsync(user,
            TokenOptions.DefaultAuthenticatorProvider, code.Replace(" ", string.Empty).Replace("-", string.Empty));

    internal Task<User?> FindByIdentifierAsync(
        ContactIdentifier contact,
        CancellationToken cancellationToken = default) =>
        contact.Kind == ContactKind.EMAIL
            ? userManager.FindByEmailAsync(contact.Value)
            : repository.FindUserByPhoneAsync(contact.Value, cancellationToken);

    internal async Task<User> GetActiveUserAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        return user is { IsActive: true } ? user : throw new BusinessException(ErrorCode.INVALID_ACCESS_TOKEN);
    }

    private async Task<object> CompleteLoginAsync(
        User user,
        string? userAgent,
        CancellationToken cancellationToken,
        string? pendingExternalProvider = null,
        string? pendingExternalProviderKey = null)
    {
        var now = timeProvider.GetUtcNow();
        if (!user.TwoFactorEnabled)
        {
            return await IssueSessionAsync(user, now, userAgent, cancellationToken);
        }

        var challenge = new TwoFactorLoginChallenge(user.Id, now, pendingExternalProvider, pendingExternalProviderKey);
        repository.AddTwoFactorLoginChallenge(challenge);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return IdentityMapper.ToTwoFactorResponse(challenge);
    }

    internal async Task<AuthenticationResponse> IssueSessionAsync(
        User user,
        DateTimeOffset now,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var roles = await GetRolesAsync(user);
        var session = new AuthSession(user.Id, userAgent, now, now.AddDays(30));
        var accessToken = tokenService.CreateAccessToken(user, roles, now, session.Id);
        var refreshToken = tokenService.CreateRefreshToken(user.Id, session.Id, now);

        repository.AddAuthSession(session);
        await repository.InsertAsync(refreshToken.RefreshToken, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return BuildResponse(user, roles, accessToken, refreshToken);
    }

    private static AuthenticationResponse BuildResponse(
        User user,
        IReadOnlyList<string> roles,
        AccessTokenResult accessToken,
        RefreshTokenResult refreshToken) =>
        IdentityMapper.ToAuthenticationResponse(
            accessToken,
            IdentityMapper.ToUserResponse(user, roles),
            refreshToken.RawToken,
            refreshToken.RefreshToken.ExpiresAt);

    private async Task<IReadOnlyList<string>> GetRolesAsync(User user) =>
        (await userManager.GetRolesAsync(user))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private async Task<bool> RotateRefreshTokenAsync(
        Guid currentTokenId,
        RefreshToken replacement,
        DateTimeOffset revokedAt,
        CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await repository.InsertAsync(replacement, cancellationToken: cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var updatedRows = await repository.ReplaceRefreshTokenAsync(currentTokenId, revokedAt, replacement, cancellationToken);
        if (updatedRows != 1)
        {
            await transaction.RollbackAsync(cancellationToken);
            repository.DetachRefreshToken(replacement);
            return false;
        }

        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public Task<bool> IsAdminSessionActiveAsync(Guid userId, Guid sessionId, CancellationToken cancellationToken) =>
        repository.IsAdminSessionActiveAsync(userId, sessionId, timeProvider.GetUtcNow(), cancellationToken);

    public async Task<IReadOnlyList<AuthSessionResponse>> GetSessionsAsync(
        Guid userId, Guid? currentSessionId, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        return await repository.LoadOtherActiveSessionsAsync(userId, now, currentSessionId, cancellationToken);
    }

    public async Task RevokeSessionAsync(
        Guid userId, Guid sessionId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var session = await repository.FindUserSessionForUpdateAsync(sessionId, userId, cancellationToken);
        if (session is null)
            throw new BusinessException(ErrorCode.SESSION_NOT_FOUND);
        session.Revoke(now);
        await repository.RevokeSessionRefreshTokensAsync(sessionId, now, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task RevokeOtherSessionsAsync(Guid userId, Guid? currentSessionId, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var sessionIds = await repository.LoadOtherActiveSessionIdsAsync(userId, now, currentSessionId, cancellationToken);
        if (sessionIds.Count == 0) return;
        await repository.RevokeSessionsAsync(sessionIds, now, cancellationToken);
        await repository.RevokeSessionsRefreshTokensAsync(sessionIds, now, cancellationToken);
    }
}
