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
    ContactChangeOtpService contactChangeOtpService,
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
        Guid userId, StartEmailChangeRequest request, CancellationToken cancellationToken) =>
        StartContactChangeAsync(userId, ContactKind.EMAIL, OtpTokenType.CONTACT_ADD,
            request.Email, request.Token, cancellationToken);

    public Task<ContactChangeResponse> StartPhoneChangeAsync(
        Guid userId, StartPhoneChangeRequest request, CancellationToken cancellationToken) =>
        StartContactChangeAsync(userId, ContactKind.PHONE, OtpTokenType.CONTACT_ADD,
            request.PhoneNumber, request.Token, cancellationToken);

    public Task<ContactChangeResponse> StartContactRemovalAsync(
        Guid userId, ContactKind contactKind, CancellationToken cancellationToken) =>
        StartContactChangeAsync(userId, contactKind, OtpTokenType.CONTACT_REMOVE, null, null, cancellationToken);

    public Task<ContactChangeResponse> StartContactVerificationAsync(
        Guid userId, ContactKind contactKind, CancellationToken cancellationToken) =>
        StartContactChangeAsync(userId, contactKind, OtpTokenType.CONTACT_REPLACE_VERIFY_CURRENT,
            null, null, cancellationToken);

    private async Task<ContactChangeResponse> StartContactChangeAsync(
        Guid userId,
        ContactKind targetKind,
        OtpTokenType type,
        string? value,
        string? grant,
        CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await userRepository.LockAccountAsync(userId, cancellationToken);
        var user = await userAccountService.GetActiveUserAsync(userId);

        ContactIdentifier recipient;
        if (value is not null)
        {
            recipient = ContactIdentifier.Parse(value);
            if (recipient.Kind != targetKind)
                throw new BusinessException(ErrorCode.CONTACT_KIND_MISMATCH);

            if (GetContactValue(user, targetKind) is not null)
            {
                await contactChangeOtpService.EnsureGrantAsync(user, targetKind, grant);
                type = OtpTokenType.CONTACT_REPLACE_CONFIRM;
            }

            await EnsureContactAvailableAsync(user, recipient, cancellationToken);
        }
        else
        {
            recipient = type == OtpTokenType.CONTACT_REMOVE
                ? GetRemovalContact(user, targetKind)
                : GetCurrentVerificationContact(user, targetKind);
        }

        var (otp, code) = await contactChangeOtpService.IssueAsync(user, type, targetKind, recipient,
            type == OtpTokenType.CONTACT_REPLACE_CONFIRM ? grant : null, cancellationToken);

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await contactSenderService.SendOtpAsync(recipient, code, cancellationToken);

        return new ContactChangeResponse(otp.Id, recipient.Kind == ContactKind.EMAIL ? "email" : "sms", otp.ExpiresAtUtc);
    }

    public async Task<(string Token, DateTimeOffset ExpiresAtUtc)> VerifyCurrentContactAsync(
        Guid userId, ContactKind targetKind, VerifyContactChangeRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await userRepository.LockAccountAsync(userId, cancellationToken);
        var user = await userAccountService.GetActiveUserAsync(userId);
        var otp = await contactChangeOtpService.GetAccountTokenAsync(user.Id, request.OtpId, cancellationToken);
        var recipient = GetCurrentVerificationContact(user, targetKind);

        var consumed = contactChangeOtpService.TryConsume(
            user, otp, OtpTokenType.CONTACT_REPLACE_VERIFY_CURRENT, targetKind, recipient, request.Code);
        var expiresAtUtc = DateTimeOffset.UtcNow.Add(ContactChangeTokenProvider.Lifetime);
        var grant = consumed ? await contactChangeOtpService.GenerateGrantAsync(user, targetKind) : null;

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (grant ?? throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE), expiresAtUtc);
    }

    public async Task<AuthenticatedUserResponse> ConfirmContactChangeAsync(
        Guid userId, ContactKind targetKind, VerifyContactChangeRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await userRepository.LockAccountAsync(userId, cancellationToken);
        var user = await userAccountService.GetActiveUserAsync(userId);
        var otp = await contactChangeOtpService.GetAccountTokenAsync(user.Id, request.OtpId, cancellationToken);
        var existingValue = GetContactValue(user, targetKind);
        var removing = otp.Type == OtpTokenType.CONTACT_REMOVE;
        string? grant = null;
        ContactIdentifier recipient;

        switch (otp.Type)
        {
            case OtpTokenType.CONTACT_REMOVE:
                recipient = GetRemovalContact(user, targetKind);
                break;
            case OtpTokenType.CONTACT_ADD when existingValue is null:
                recipient = ContactIdentifier.Parse(otp.Contact);
                break;
            case OtpTokenType.CONTACT_REPLACE_CONFIRM when existingValue is not null:
                grant = request.Token;
                await contactChangeOtpService.EnsureGrantAsync(user, targetKind, grant);
                recipient = ContactIdentifier.Parse(otp.Contact);
                break;
            default:
                throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);
        }

        if ((!removing && recipient.Kind != targetKind) ||
            !contactChangeOtpService.TryConsume(user, otp, otp.Type, targetKind, recipient, request.Code, grant))
        {
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);
        }

        if (!removing) await EnsureContactAvailableAsync(user, recipient, cancellationToken);
        if (targetKind == ContactKind.EMAIL)
        {
            user.Email = removing ? null : recipient.Value;
            user.EmailConfirmed = !removing;
        }
        else
        {
            user.PhoneNumber = removing ? null : recipient.Value;
            user.PhoneNumberConfirmed = !removing;
        }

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
        var currentValue = GetContactValue(user, target.Kind);

        if (currentValue is not null && ContactIdentifier.Parse(currentValue) == target)
            throw new BusinessException(ErrorCode.CONTACT_UNCHANGED);

        var existing = await userRepository.FindByIdentifierAsync(
            target,
            cancellationToken);

        if (existing is not null && existing.Id != user.Id)
            throw new BusinessException(ErrorCode.DUPLICATE_CONTACT);
    }

    private static ContactIdentifier GetRemovalContact(User user, ContactKind kind)
    {
        if (GetContactValue(user, kind) is null)
            throw new BusinessException(ErrorCode.CONTACT_UNCHANGED);

        return GetVerifiedContact(user, OtherContactKind(kind))
            ?? throw new BusinessException(ErrorCode.VERIFIED_CONTACT_REQUIRED);
    }

    private static ContactIdentifier GetCurrentVerificationContact(User user, ContactKind kind)
    {
        if (GetContactValue(user, kind) is null)
            throw new BusinessException(ErrorCode.CONTACT_UNCHANGED);

        return GetVerifiedContact(user, kind) ?? GetVerifiedContact(user, OtherContactKind(kind))
            ?? throw new BusinessException(ErrorCode.VERIFIED_CONTACT_REQUIRED);
    }

    private static ContactIdentifier? GetVerifiedContact(User user, ContactKind kind)
    {
        var confirmed = kind == ContactKind.EMAIL ? user.EmailConfirmed : user.PhoneNumberConfirmed;
        return confirmed && GetContactValue(user, kind) is { } value ? ContactIdentifier.Parse(value) : null;
    }

    private static ContactKind OtherContactKind(ContactKind kind) =>
        kind == ContactKind.EMAIL ? ContactKind.PHONE : ContactKind.EMAIL;

    private static string? GetContactValue(User user, ContactKind kind) =>
        kind == ContactKind.EMAIL ? user.Email : user.PhoneNumber;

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
