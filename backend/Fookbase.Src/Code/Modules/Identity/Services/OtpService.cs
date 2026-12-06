using Fookbase.Api.Modules.Identity.Repositories;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Fookbase.Api.Modules.Identity.Abstractions;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class OtpService(
    IdentityChallengesRepository repository,
    FookbaseUnitOfWork unitOfWork,
    IContactOtpSender contactOtpSender,
    TimeProvider timeProvider,
    ILogger<OtpService> logger)
{
    public async Task<RegistrationChallenge> StartRegistrationAsync(
        ContactIdentifier contact,
        string passwordHash,
        string firstName,
        string lastName,
        DateOnly dateOfBirth,
        Gender gender,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var code = CreateCode();
        var codeHash = Hash(code);
        var challenge = await repository.FindRegistrationChallengeByContactAsync(contact, cancellationToken);
        if (challenge is null)
        {
            challenge = new RegistrationChallenge(contact, codeHash, passwordHash, firstName, lastName, dateOfBirth, gender, now);
            await repository.InsertAsync(challenge, cancellationToken: cancellationToken);
        }
        else if (!challenge.TryRestart(codeHash, passwordHash, firstName, lastName, dateOfBirth, gender, now))
        {
            throw new BusinessException(ErrorCode.REGISTRATION_SEND_LIMIT);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await SendRegistrationCodeAsync(challenge, code, cancellationToken);
        return challenge;
    }

    public async Task<RegistrationChallenge> ResendRegistrationAsync(
        Guid challengeId,
        CancellationToken cancellationToken = default)
    {
        var challenge = await repository.FindRegistrationChallengeForUpdateAsync(challengeId, cancellationToken);
        if (challenge is null) throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);

        var now = timeProvider.GetUtcNow();
        var code = CreateCode();
        if (!challenge.TryResend(Hash(code), now))
        {
            throw new BusinessException(ErrorCode.REGISTRATION_RESEND_UNAVAILABLE);
        }

        await SendRegistrationCodeAsync(challenge, code, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return challenge;
    }

    public async Task<(RegistrationChallenge Challenge, DateTimeOffset VerifiedAtUtc)> VerifyRegistrationAsync(
        Guid challengeId,
        string? code,
        CancellationToken cancellationToken = default)
    {
        if (challengeId == Guid.Empty || !IsValidCode(code)) throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);
        var challenge = await repository.FindRegistrationChallengeAsync(challengeId, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (challenge is null || !challenge.IsUsableAt(now)) throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);

        if (!MatchesHash(challenge.CodeHash, Hash(code!)))
        {
            await repository.IncrementRegistrationAttemptsAsync(challenge, now, cancellationToken);
            throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);
        }

        return (challenge, now);
    }

    // The caller owns the transaction that creates the account or changes its password.
    public async Task ConsumeRegistrationAsync(
        RegistrationChallenge challenge,
        string code,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var codeHash = Hash(code);
        var consumed = await repository.TryConsumeRegistrationChallengeAsync(challenge, now, codeHash, cancellationToken);
        if (consumed != 1) throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);
    }

    public async Task SendPasswordResetAsync(
        Guid userId,
        ContactIdentifier contact,
        CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var code = CreateCode();
        var codeHash = Hash(code);
        var challenge = await repository.FindPasswordResetOtpForUpdateAsync(userId, cancellationToken);
        if (challenge is null)
        {
            challenge = new PasswordResetOtp(userId, contact.Value, codeHash, now);
            repository.AddPasswordResetOtp(challenge);
        }
        else if (!challenge.TryResend(codeHash, now))
        {
            return;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        try
        {
            await contactOtpSender.SendAsync(contact, code, cancellationToken);
        }
        catch (Exception exception) when (exception is not BusinessException and not OperationCanceledException)
        {
            logger.LogWarning(exception, "Unable to send password reset SMS for user {UserId}.", userId);
            repository.RemovePasswordResetOtp(challenge);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw new BusinessException(ErrorCode.SMS_UNAVAILABLE);
        }
    }

    public async Task<(PasswordResetOtp Challenge, DateTimeOffset VerifiedAtUtc)> VerifyPasswordResetAsync(
        Guid userId,
        string phoneNumber,
        string? code,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidCode(code)) throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
        var challenge = await repository.FindPasswordResetOtpAsync(userId, phoneNumber, cancellationToken);
        var now = timeProvider.GetUtcNow();
        if (challenge is null || !challenge.IsUsableAt(now) || !MatchesHash(challenge.CodeHash, Hash(code!)))
        {
            if (challenge is not null && challenge.IsUsableAt(now))
            {
                await repository.IncrementPasswordResetAttemptsAsync(challenge, now, cancellationToken);
            }
            throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
        }

        return (challenge, now);
    }

    public async Task ConsumePasswordResetAsync(
        PasswordResetOtp challenge,
        string code,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        var codeHash = Hash(code);
        var consumed = await repository.TryConsumePasswordResetOtpAsync(challenge, now, codeHash, cancellationToken);
        if (consumed != 1) throw new BusinessException(ErrorCode.INVALID_PASSWORD_RESET);
    }

    private async Task SendRegistrationCodeAsync(RegistrationChallenge challenge, string code, CancellationToken cancellationToken)
    {
        try
        {
            await contactOtpSender.SendAsync(new ContactIdentifier(challenge.ContactKind, challenge.Contact), code, cancellationToken);
        }
        catch (Exception exception) when (exception is not BusinessException and not OperationCanceledException)
        {
            logger.LogWarning(exception, "Unable to deliver a registration verification code through {ContactKind}.", challenge.ContactKind);
            await repository.DeleteAsync(challenge, cancellationToken: cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            throw new BusinessException(challenge.ContactKind == ContactKind.EMAIL
                ? ErrorCode.EMAIL_DELIVERY_UNAVAILABLE
                : ErrorCode.SMS_DELIVERY_UNAVAILABLE);
        }
    }

    internal static bool IsValidCode(string? code) =>
        !string.IsNullOrWhiteSpace(code) && code.Length == 6 && code.All(char.IsAsciiDigit);

    internal static string CreateCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture);

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static bool MatchesHash(string expected, string supplied) =>
        CryptographicOperations.FixedTimeEquals(Convert.FromHexString(expected), Convert.FromHexString(supplied));
}
