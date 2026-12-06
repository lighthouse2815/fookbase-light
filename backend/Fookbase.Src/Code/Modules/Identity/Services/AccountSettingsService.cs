using System.Security.Cryptography;
using System.Text;
using Fookbase.Api.Modules.Identity.Abstractions;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Config;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class AccountSettingsService(
    UserManager<User> userManager,
    AuthenticationService authenticationService,
    IdentityChallengesRepository repository,
    FookbaseUnitOfWork unitOfWork,
    IContactOtpSender contactOtpSender,
    JwtOptions jwtOptions,
    TimeProvider timeProvider,
    ILogger<AccountSettingsService> logger)
{
    public async Task<AuthenticatedUserResponse> ChangeUsernameAsync(
        Guid userId, string username, CancellationToken cancellationToken)
    {
        username = username.Trim();
        if (!LoginIdentifierAttribute.IsSupportedUsername(username) || EmailOrPhoneNumberAttribute.IsValidIdentifier(username))
        {
            throw new BusinessException(ErrorCode.INVALID_USERNAME);
        }

        var user = await authenticationService.GetActiveUserAsync(userId);
        if (user.UserName != username)
        {
            await SaveIdentityAsync(() => userManager.SetUserNameAsync(user, username));
        }

        return await authenticationService.GetCurrentUserAsync(userId, cancellationToken);
    }

    public async Task<ContactChangeResponse> StartContactChangeAsync(
        Guid userId, ContactKind targetKind, string? value, CancellationToken cancellationToken)
    {
        var target = value is null ? new ContactIdentifier(targetKind, string.Empty) : ContactIdentifier.Parse(value);
        if (target.Kind != targetKind) throw new BusinessException(ErrorCode.INVALID_REQUEST);

        using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await repository.LockAccountAsync(userId, cancellationToken);
        var user = await authenticationService.GetActiveUserAsync(userId);
        var existingValue = targetKind == ContactKind.EMAIL ? user.Email : user.PhoneNumber;
        var removing = value is null;
        var requiresCurrent = !removing && !string.IsNullOrWhiteSpace(existingValue);
        var recipient = removing ? GetRemovalContact(user, targetKind)
            : requiresCurrent ? GetVerificationContact(user, targetKind)
                ?? throw new BusinessException(ErrorCode.VERIFIED_CONTACT_REQUIRED) : target;
        if (!removing) await EnsureContactAvailableAsync(user, target, cancellationToken);

        var challenge = await repository.FindContactChangeAsync(userId, cancellationToken);
        if (challenge is null)
        {
            challenge = new ContactChangeChallenge(userId);
            repository.AddContactChange(challenge);
        }

        var challengeId = Guid.NewGuid();
        var code = OtpService.CreateCode();
        var now = timeProvider.GetUtcNow();
        var codeHash = HashCode(challengeId, recipient, destination: !requiresCurrent, code);
        if (!challenge.TryStart(challengeId, target, user.SecurityStamp, codeHash, !requiresCurrent, now))
        {
            throw new BusinessException(ErrorCode.RATE_LIMIT_EXCEEDED);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await SendCodeAsync(challenge, recipient, code, cancellationToken);
    }

    public async Task<ContactChangeResponse> VerifyCurrentContactAsync(
        Guid userId, Guid challengeId, string code, CancellationToken cancellationToken)
    {
        using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await repository.LockAccountAsync(userId, cancellationToken);
        var user = await authenticationService.GetActiveUserAsync(userId);
        var challenge = await GetChallengeAsync(user, challengeId, currentContactVerified: false, cancellationToken);
        var currentContact = GetVerificationContact(user, challenge.TargetKind)
            ?? throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);

        if (!MatchesCode(challenge, currentContact, code))
        {
            challenge.RejectCode();
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);
        }

        var target = new ContactIdentifier(challenge.TargetKind, challenge.TargetValue);
        await EnsureContactAvailableAsync(user, target, cancellationToken);
        string targetCode;
        do
        {
            targetCode = OtpService.CreateCode();
        } while (targetCode == code);

        challenge.VerifyCurrentContact(HashCode(challengeId, target, destination: true, targetCode), timeProvider.GetUtcNow());
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await SendCodeAsync(challenge, target, targetCode, cancellationToken);
    }

    public async Task<AuthenticatedUserResponse> ConfirmContactChangeAsync(
        Guid userId, Guid challengeId, string code, CancellationToken cancellationToken)
    {
        using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await repository.LockAccountAsync(userId, cancellationToken);
        var user = await authenticationService.GetActiveUserAsync(userId);
        var challenge = await GetChallengeAsync(user, challengeId, currentContactVerified: true, cancellationToken);
        var target = new ContactIdentifier(challenge.TargetKind, challenge.TargetValue);

        var removing = target.Value.Length == 0;
        var recipient = removing ? GetRemovalContact(user, target.Kind) : target;
        if (!MatchesCode(challenge, recipient, code))
        {
            challenge.RejectCode();
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);
        }

        if (!removing) await EnsureContactAvailableAsync(user, target, cancellationToken);
        if (target.Kind == ContactKind.EMAIL)
        {
            user.Email = removing ? null : target.Value;
            user.EmailConfirmed = !removing;
        }
        else
        {
            user.PhoneNumber = removing ? null : target.Value;
            user.PhoneNumberConfirmed = !removing;
        }

        challenge.Complete(timeProvider.GetUtcNow());
        await SaveIdentityAsync(() => userManager.UpdateSecurityStampAsync(user));
        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await authenticationService.GetCurrentUserAsync(userId, cancellationToken);
    }

    private async Task<ContactChangeChallenge> GetChallengeAsync(
        User user, Guid challengeId, bool currentContactVerified, CancellationToken cancellationToken)
    {
        var challenge = await repository.FindContactChangeAsync(user.Id, cancellationToken);
        return challenge is not null &&
            challenge.IsUsable(challengeId, user.SecurityStamp, currentContactVerified, timeProvider.GetUtcNow())
            ? challenge
            : throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);
    }

    private async Task EnsureContactAvailableAsync(User user, ContactIdentifier target, CancellationToken cancellationToken)
    {
        var currentValue = target.Kind == ContactKind.EMAIL ? user.Email : user.PhoneNumber;
        if (!string.IsNullOrWhiteSpace(currentValue) && ContactIdentifier.Parse(currentValue) == target)
        {
            throw new BusinessException(ErrorCode.CONTACT_UNCHANGED);
        }

        var existing = await authenticationService.FindByIdentifierAsync(target, cancellationToken);
        if (existing is not null && existing.Id != user.Id)
        {
            throw new BusinessException(ErrorCode.DUPLICATE_CONTACT);
        }
    }

    private static ContactIdentifier GetRemovalContact(User user, ContactKind kind)
    {
        var existingValue = kind == ContactKind.EMAIL ? user.Email : user.PhoneNumber;
        if (string.IsNullOrWhiteSpace(existingValue)) throw new BusinessException(ErrorCode.CONTACT_UNCHANGED);
        var remaining = GetVerificationContact(user, kind);
        if (remaining is null || remaining.Kind == kind) throw new BusinessException(ErrorCode.VERIFIED_CONTACT_REQUIRED);
        return remaining;
    }

    private static ContactIdentifier? GetVerificationContact(User user, ContactKind targetKind)
    {
        var email = user.EmailConfirmed && !string.IsNullOrWhiteSpace(user.Email) ? ContactIdentifier.Parse(user.Email) : null;
        var phone = user.PhoneNumberConfirmed && !string.IsNullOrWhiteSpace(user.PhoneNumber)
            ? ContactIdentifier.Parse(user.PhoneNumber)
            : null;
        return targetKind == ContactKind.EMAIL ? phone ?? email : email ?? phone;
    }

    private async Task<ContactChangeResponse> SendCodeAsync(
        ContactChangeChallenge challenge, ContactIdentifier contact, string code, CancellationToken cancellationToken)
    {
        try
        {
            await contactOtpSender.SendAsync(contact, code, cancellationToken);
        }
        catch (Exception exception) when (exception is not BusinessException and not OperationCanceledException)
        {
            logger.LogWarning(exception, "Unable to send a contact change code through {ContactKind}.", contact.Kind);
            throw new BusinessException(contact.Kind == ContactKind.EMAIL
                ? ErrorCode.EMAIL_DELIVERY_UNAVAILABLE
                : ErrorCode.SMS_DELIVERY_UNAVAILABLE);
        }

        return new ContactChangeResponse(
            challenge.ChallengeId, contact.Kind == ContactKind.EMAIL ? "email" : "sms", challenge.ExpiresAtUtc, !challenge.CurrentContactVerified);
    }

    private bool MatchesCode(ContactChangeChallenge challenge, ContactIdentifier contact, string code) =>
        OtpService.IsValidCode(code) && CryptographicOperations.FixedTimeEquals(challenge.CodeHash,
            HashCode(challenge.ChallengeId, contact, challenge.CurrentContactVerified, code));

    private byte[] HashCode(Guid challengeId, ContactIdentifier contact, bool destination, string code) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(jwtOptions.SigningKey),
            Encoding.UTF8.GetBytes($"contact-change:{challengeId:N}:{destination}:{contact.Kind}:{contact.Value}:{code}"));

    private static async Task SaveIdentityAsync(Func<Task<IdentityResult>> save)
    {
        IdentityResult result;
        try
        {
            result = await save();
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation } postgres)
        {
            throw postgres.ConstraintName switch
            {
                "UserNameIndex" => new BusinessException(ErrorCode.DUPLICATE_USERNAME),
                "EmailIndex" or "PhoneNumberIndex" => new BusinessException(ErrorCode.DUPLICATE_CONTACT),
                _ => exception
            };
        }

        if (result.Succeeded) return;

        var error = result.Errors.FirstOrDefault()?.Code switch
        {
            nameof(IdentityErrorDescriber.DuplicateUserName) => ErrorCode.DUPLICATE_USERNAME,
            nameof(IdentityErrorDescriber.InvalidUserName) => ErrorCode.INVALID_USERNAME,
            nameof(IdentityErrorDescriber.DuplicateEmail) => ErrorCode.DUPLICATE_CONTACT,
            nameof(IdentityErrorDescriber.ConcurrencyFailure) => ErrorCode.ACCOUNT_UPDATE_CONFLICT,
            _ => ErrorCode.INVALID_REQUEST
        };
        throw new BusinessException(error);
    }
}
