using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Mappers;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class PasswordService(
    UserManager<User> userManager,
    UserAccountService userAccountService,
    UserRepository userRepository,
    PasswordResetOtpService passwordResetOtpService,
    ContactSenderService contactSenderService,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    AuthSessionService authSessionService,
    AuthenticationService authenticationService)
{
    public async Task StartPasswordResetAsync(
        ForgotPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        var contact = ContactIdentifier.Parse(request.Identifier);

        if (contact.Kind == ContactKind.PHONE)
        {
            await SendPhonePasswordResetAsync(contact, cancellationToken);
            return;
        }

        var user = await userRepository.FindByIdentifierAsync(contact, cancellationToken);
        if (user is null || !user.IsActive)
        {
            return;
        }

        var token = await userManager.GeneratePasswordResetTokenAsync(user);

        await contactSenderService.SendPasswordResetLinkAsync(
            user.Email!,
            token,
            cancellationToken);
    }

    public async Task<string> VerifyPasswordResetCodeAsync(
        VerifyPasswordResetCodeRequest request,
        CancellationToken cancellationToken = default)
    {
        var contact = ContactIdentifier.Parse(request.Identifier);

        if (contact.Kind != ContactKind.PHONE)
        {
            throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
        }

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);

        var user = await userRepository.FindByIdentifierAsync(
            contact,
            cancellationToken);

        if (user is null || !user.IsActive)
        {
            throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
        }

        var consumed = await passwordResetOtpService.TryConsumeAsync(
            user.Id,
            contact.Value,
            request.Code,
            DateTimeOffset.UtcNow,
            cancellationToken);

        var token = consumed ? await userManager.GeneratePasswordResetTokenAsync(user) : null;

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return token ?? throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
    }

    public async Task<bool> ResetPasswordAsync(
        ResetPasswordRequest request,
        Guid? currentUserId,
        Guid? currentSessionId,
        CancellationToken cancellationToken = default)
    {
        var contact = ContactIdentifier.Parse(request.Identifier);

        if (contact.Kind == ContactKind.PHONE)
        {
            await ResetPhonePasswordAsync(
                contact,
                request,
                cancellationToken);

            return false;
        }

        var user = await userRepository.FindByIdentifierAsync(contact, cancellationToken);
        if (user is null || !user.IsActive)
        {
            throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
        }

        var now = DateTimeOffset.UtcNow;

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);

        var sessionPreserved = currentUserId == user.Id && currentSessionId is Guid sessionId &&
            user.EmailConfirmed && !await userManager.HasPasswordAsync(user) &&
            await authSessionService.FindActiveSessionAsync(user.Id, sessionId, now, cancellationToken) is not null;

        var result = await userManager.ResetPasswordAsync(
            user,
            request.Token!,
            request.Password);

        if (!result.Succeeded)
        {
            throw new BusinessException(ErrorCode.VALIDATION_FAILED, UserAccountMapper.ToIdentityErrors(result));
        }

        if (sessionPreserved)
        {
            await authSessionService.RevokeOtherSessionsAsync(
                user.Id,
                currentSessionId,
                now,
                cancellationToken);
        }
        else
        {
            await authSessionService.RevokeAllRefreshTokensAsync(
                user.Id,
                now,
                cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return sessionPreserved;
    }

    private async Task SendPhonePasswordResetAsync(
        ContactIdentifier contact,
        CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);

        var user = await userRepository.FindByIdentifierAsync(contact, cancellationToken);

        if (user is null || !user.IsActive) return;

        var code = await passwordResetOtpService.IssueAsync(
            user.Id,
            contact.Value,
            DateTimeOffset.UtcNow,
            cancellationToken);

        if (code is null) return;

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await contactSenderService.SendOtpAsync(
            contact,
            code,
            cancellationToken);
    }

    private async Task ResetPhonePasswordAsync(
        ContactIdentifier contact,
        ResetPasswordRequest request,
        CancellationToken cancellationToken)
    {
        var token = request.Token;

        if (string.IsNullOrWhiteSpace(token) && string.IsNullOrWhiteSpace(request.Code))
        {
            throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
        }

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);

        var user = await userRepository.FindByIdentifierAsync(contact, cancellationToken);
        if (user is null || !user.IsActive)
        {
            throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
        }

        var now = DateTimeOffset.UtcNow;
        if (string.IsNullOrWhiteSpace(token))
        {
            var consumed = await passwordResetOtpService.TryConsumeAsync(
                user.Id,
                contact.Value,
                request.Code!,
                now,
                cancellationToken);

            if (!consumed)
            {
                await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
            }

            token = await userManager.GeneratePasswordResetTokenAsync(user);
        }

        var reset = await userManager.ResetPasswordAsync(user, token, request.Password);
        if (!reset.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new BusinessException(ErrorCode.VALIDATION_FAILED, UserAccountMapper.ToIdentityErrors(reset));
        }

        await authSessionService.RevokeAllRefreshTokensAsync(user.Id, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<AuthenticationResponse> ChangePasswordAsync(
        Guid userId,
        ChangePasswordRequest request,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var user = await userAccountService.GetActiveUserAsync(userId);

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var result = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!result.Succeeded)
        {
            throw new BusinessException(ErrorCode.VALIDATION_FAILED, UserAccountMapper.ToIdentityErrors(result));
        }

        var now = DateTimeOffset.UtcNow;
        await authSessionService.RevokeOtherSessionsAsync(user.Id, null, now, cancellationToken);
        var session = await authenticationService.IssueSessionAsync(user, userAgent, cancellationToken, issuedAt: now);
        await transaction.CommitAsync(cancellationToken);
        return session;
    }
}
