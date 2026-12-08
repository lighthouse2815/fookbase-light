using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Mappers;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class TwoFactorService(
    UserManager<User> userManager,
    UserAccountService userAccountService,
    AuthenticationService authenticationService,
    AuthSessionService authSessionService,
    TwoFactorLoginChallengeRepository twoFactorLoginChallengeRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork)
{
    public async Task<AuthenticationResponse> VerifyTwoFactorAsync(TwoFactorVerifyRequest request,
        string? userAgent, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Challenge) || string.IsNullOrWhiteSpace(request.Code) ||
            !Guid.TryParseExact(request.Challenge, "N", out var challengeId))
            throw new BusinessException(ErrorCode.INVALID_TWO_FACTOR_CHALLENGE);
        var now = DateTimeOffset.UtcNow;
        var challenge = await twoFactorLoginChallengeRepository.FindByIdAsync(challengeId, cancellationToken);
        if (challenge is null || !challenge.IsUsableAt(now))
            throw new BusinessException(ErrorCode.INVALID_TWO_FACTOR_CHALLENGE);
        var user = await userManager.FindByIdAsync(challenge.UserId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled ||
            user.IsRestrictedByModerationAt(DateTimeOffset.UtcNow))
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
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return await authenticationService.IssueSessionAsync(user, userAgent, cancellationToken, issuedAt: now);
    }

    public async Task<SecurityStateResponse> GetSecurityAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await userAccountService.GetActiveUserAsync(userId);
        var now = DateTimeOffset.UtcNow;
        return UserAccountMapper.ToSecurityStateResponse(user,
            await userManager.CountRecoveryCodesAsync(user),
            await authSessionService.CountActiveSessionsAsync(userId, now, cancellationToken),
            await userManager.HasPasswordAsync(user));
    }

    public async Task<TwoFactorSetupResponse> SetupTwoFactorAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await userAccountService.GetActiveUserAsync(userId);
        if (user.TwoFactorEnabled)
            throw new BusinessException(ErrorCode.TWO_FACTOR_ALREADY_ENABLED);
        var reset = await userManager.ResetAuthenticatorKeyAsync(user);
        if (!reset.Succeeded)
            throw new BusinessException(ErrorCode.TWO_FACTOR_SETUP_FAILED);

        var key = await userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrWhiteSpace(key))
            throw new BusinessException(ErrorCode.TWO_FACTOR_SETUP_FAILED);
        var issuer = Uri.EscapeDataString("Fookbase");
        var label = Uri.EscapeDataString($"Fookbase:{user.Email}");
        return new TwoFactorSetupResponse(key,
            $"otpauth://totp/{label}?secret={Uri.EscapeDataString(key)}&issuer={issuer}&digits=6");
    }

    public async Task<TwoFactorRecoveryCodesResponse> EnableTwoFactorAsync(Guid userId, TwoFactorCodeRequest request,
        CancellationToken cancellationToken = default)
    {
        var code = request.Code;

        var user = await userAccountService.GetActiveUserAsync(userId);
        if (user.TwoFactorEnabled)
            throw new BusinessException(ErrorCode.TWO_FACTOR_ALREADY_ENABLED);
        if (!await VerifyAuthenticatorCodeAsync(user, code))
            throw new BusinessException(ErrorCode.INVALID_TWO_FACTOR_CODE with { Type = ApplicationErrorType.VALIDATION });

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var enable = await userManager.SetTwoFactorEnabledAsync(user, true);
        if (!enable.Succeeded)
            throw new BusinessException(ErrorCode.TWO_FACTOR_ENABLE_FAILED);
        var codes = (await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10))?.ToArray();
        if (codes is not { Length: > 0 })
            throw new BusinessException(ErrorCode.TWO_FACTOR_ENABLE_FAILED);
        await transaction.CommitAsync(cancellationToken);
        return new TwoFactorRecoveryCodesResponse(codes);
    }

    public async Task<TwoFactorRecoveryCodesResponse> RegenerateRecoveryCodesAsync(Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null || !user.IsActive || !user.TwoFactorEnabled)
            throw new BusinessException(ErrorCode.TWO_FACTOR_NOT_ENABLED);
        var codes = await userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        return new TwoFactorRecoveryCodesResponse(codes?.ToArray() ?? []);
    }

    public async Task DisableTwoFactorAsync(Guid userId, DisableTwoFactorRequest request,
        CancellationToken cancellationToken = default)
    {
        var currentPassword = request.CurrentPassword;

        var user = await userAccountService.GetActiveUserAsync(userId);
        if (string.IsNullOrWhiteSpace(currentPassword) || !await userManager.CheckPasswordAsync(user, currentPassword))
            throw new BusinessException(ErrorCode.INVALID_CREDENTIALS with { Type = ApplicationErrorType.VALIDATION });

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var disable = await userManager.SetTwoFactorEnabledAsync(user, false);
        if (!disable.Succeeded || !(await userManager.ResetAuthenticatorKeyAsync(user)).Succeeded)
            throw new BusinessException(ErrorCode.TWO_FACTOR_DISABLE_FAILED);
        await authSessionService.RevokeOtherSessionsAsync(userId, null, DateTimeOffset.UtcNow, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private async Task<bool> VerifyAuthenticatorCodeAsync(User user, string? code) =>
        !string.IsNullOrWhiteSpace(code) && await userManager.VerifyTwoFactorTokenAsync(user,
            TokenOptions.DefaultAuthenticatorProvider, code.Replace(" ", string.Empty).Replace("-", string.Empty));
}
