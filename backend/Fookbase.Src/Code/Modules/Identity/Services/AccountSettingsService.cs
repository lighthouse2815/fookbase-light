using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Mappers;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class AccountSettingsService(
    UserManager<User> userManager,
    UserAccountService userAccountService,
    AuthenticationService authenticationService,
    UserRepository userRepository,
    ContactChangeChallengeService contactChangeChallengeService,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    ContactSenderService contactSenderService)
{
    public async Task<AuthenticatedUserResponse> ChangeUsernameAsync(
        Guid userId,
        ChangeUsernameRequest request,
        CancellationToken cancellationToken)
    {
        var username = request.Username.Trim();

        var user = await userAccountService.GetActiveUserAsync(userId);

        if (user.UserName == username)
        {
            throw new BusinessException(ErrorCode.USERNAME_UNCHANGED);
        }

        await SaveIdentityAsync(() => userManager.SetUserNameAsync(user, username));

        return UserAccountMapper.ToUserResponse(
            user,
            await authenticationService.GetRolesAsync(user));
    }

    public Task<ContactChangeResponse> StartEmailChangeAsync(
        Guid userId,
        StartEmailChangeRequest request,
        CancellationToken cancellationToken) =>
        StartContactChangeAsync(
            userId,
            ContactKind.EMAIL,
            request.Email,
            cancellationToken);

    public Task<ContactChangeResponse> StartPhoneChangeAsync(
        Guid userId,
        StartPhoneChangeRequest request,
        CancellationToken cancellationToken) =>
        StartContactChangeAsync(
            userId,
            ContactKind.PHONE,
            request.PhoneNumber,
            cancellationToken);

    public Task<ContactChangeResponse> StartContactRemovalAsync(
        Guid userId,
        ContactKind contactKind,
        CancellationToken cancellationToken) =>
        StartContactChangeAsync(
            userId,
            contactKind,
            null,
            cancellationToken);

    private async Task<ContactChangeResponse> StartContactChangeAsync(
        Guid userId,
        ContactKind targetKind,
        string? value,
        CancellationToken cancellationToken)
    {
        var target = value is null
            ? new ContactIdentifier(targetKind, string.Empty)
            : ContactIdentifier.Parse(value);

        if (target.Kind != targetKind)
            throw new BusinessException(ErrorCode.CONTACT_KIND_MISMATCH);

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await userRepository.LockAccountAsync(userId, cancellationToken);
        var user = await userAccountService.GetActiveUserAsync(userId);

        var existingValue = targetKind == ContactKind.EMAIL ? user.Email : user.PhoneNumber;
        var removing = value is null;
        var requiresCurrent = !removing && existingValue is not null;

        var recipient = removing
            ? GetRemovalContact(user, targetKind)
            : requiresCurrent
            ? GetVerificationContact(user, targetKind) ?? throw new BusinessException(ErrorCode.VERIFIED_CONTACT_REQUIRED)
            : target;

        if (!removing)
            await EnsureContactAvailableAsync(
                user,
                target,
                cancellationToken);

        var (challenge, code) = await contactChangeChallengeService.StartAsync(
            user, target, recipient, readyToConfirm: !requiresCurrent, cancellationToken);

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await contactSenderService.SendOtpAsync(
            recipient,
            code,
            cancellationToken);

        return ContactChangeChallengeMapper.ToContactChangeResponse(
            challenge,
            recipient.Kind);
    }

    public async Task<ContactChangeResponse> VerifyCurrentContactAsync(
        Guid userId,
        VerifyContactChangeRequest request,
        CancellationToken cancellationToken)
    {
        var code = request.Code;

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await userRepository.LockAccountAsync(userId, cancellationToken);
        var user = await userAccountService.GetActiveUserAsync(userId);

        var challenge = await contactChangeChallengeService.GetChallengeAsync(
            user,
            currentContactVerified: false,
            cancellationToken);

        var currentContact = GetVerificationContact(user, challenge.TargetKind)
            ?? throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);

        if (!contactChangeChallengeService.TryConsumeCode(challenge, currentContact, code))
        {
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);
        }

        var target = new ContactIdentifier(challenge.TargetKind, challenge.TargetValue);
        await EnsureContactAvailableAsync(user, target, cancellationToken);
        var targetCode = contactChangeChallengeService.IssueTargetCode(challenge, target, code);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await contactSenderService.SendOtpAsync(target, targetCode, cancellationToken);
        return ContactChangeChallengeMapper.ToContactChangeResponse(challenge, target.Kind);
    }

    public async Task<AuthenticatedUserResponse> ConfirmContactChangeAsync(
        Guid userId, VerifyContactChangeRequest request, CancellationToken cancellationToken)
    {
        var code = request.Code;

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await userRepository.LockAccountAsync(userId, cancellationToken);
        var user = await userAccountService.GetActiveUserAsync(userId);
        var challenge = await contactChangeChallengeService.GetChallengeAsync(
            user, currentContactVerified: true, cancellationToken);
        var target = new ContactIdentifier(challenge.TargetKind, challenge.TargetValue);

        var removing = target.Value.Length == 0;
        var recipient = removing ? GetRemovalContact(user, target.Kind) : target;
        if (!contactChangeChallengeService.TryConsumeCode(challenge, recipient, code))
        {
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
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

        challenge.Complete(DateTimeOffset.UtcNow);
        await SaveIdentityAsync(() => userManager.UpdateSecurityStampAsync(user));
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await userAccountService.GetCurrentUserAsync(userId, cancellationToken);
    }

    private async Task EnsureContactAvailableAsync(
        User user,
        ContactIdentifier target,
        CancellationToken cancellationToken)
    {
        var currentValue = target.Kind == ContactKind.EMAIL
            ? user.Email
            : user.PhoneNumber;

        if (currentValue is not null && ContactIdentifier.Parse(currentValue) == target)
            throw new BusinessException(ErrorCode.CONTACT_UNCHANGED);

        var existing = await userRepository.FindByIdentifierAsync(
            target,
            cancellationToken);

        if (existing is not null && existing.Id != user.Id)
            throw new BusinessException(ErrorCode.DUPLICATE_CONTACT);
    }

    // Xác minh liên hệ còn lại trước khi gỡ.
    private static ContactIdentifier GetRemovalContact(User user, ContactKind kind)
    {
        var existingValue = kind == ContactKind.EMAIL
            ? user.Email
            : user.PhoneNumber;

        if (existingValue is null)
            throw new BusinessException(ErrorCode.CONTACT_UNCHANGED);

        var remaining = GetVerificationContact(user, kind);

        if (remaining is null || remaining.Kind == kind)
            throw new BusinessException(ErrorCode.VERIFIED_CONTACT_REQUIRED);

        return remaining;
    }

    private static ContactIdentifier? GetVerificationContact(User user, ContactKind targetKind)
    {
        var email = user.EmailConfirmed && user.Email is not null
            ? ContactIdentifier.Parse(user.Email)
            : null;

        var phone = user.PhoneNumberConfirmed && user.PhoneNumber is not null
            ? ContactIdentifier.Parse(user.PhoneNumber)
            : null;

        return targetKind == ContactKind.EMAIL
            ? phone ?? email
            : email ?? phone;
    }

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
