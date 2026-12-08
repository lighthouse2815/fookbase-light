using System.Globalization;
using System.Text;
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

public sealed class RegistrationChallengeService(
    UserManager<User> userManager,
    UserRepository userRepository,
    UserAccountService userAccountService,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    RegistrationChallengeRepository registrationChallengeRepository,
    ContactSenderService contactSenderService,
    AuthenticationService authenticationService)
{
    public async Task<RegistrationChallengeResponse> StartAsync(
        RegistrationStartRequest request,
        CancellationToken cancellationToken = default)
    {
        var contact = ContactIdentifier.Parse(request.Contact);

        if (await userRepository.ContactExistsAsync(contact, cancellationToken))
        {
            throw new BusinessException(ErrorCode.DUPLICATE_CONTACT);
        }

        var passwordHash = userManager.PasswordHasher.HashPassword(
            new User(
                Guid.NewGuid(),
                null,
                "pending",
                DateTimeOffset.UtcNow),
            request.Password);

        var firstName = request.FirstName.Trim();
        var lastName = request.LastName.Trim();
        var dateOfBirth = request.DateOfBirth!.Value;
        var gender = request.Gender!.Value;
        var code = OtpCode.Create();
        var codeHash = OtpCode.Hash(code);

        var challenge = await registrationChallengeRepository.FindAsync(
            item => item.Contact == contact.Value,
            includeDetails: false,
            cancellationToken: cancellationToken);

        if (challenge is null)
        {
            challenge = new RegistrationChallenge(
                contact,
                codeHash,
                passwordHash,
                firstName,
                lastName,
                dateOfBirth,
                gender,
                DateTimeOffset.UtcNow);

            await registrationChallengeRepository.InsertAsync(
                challenge,
                cancellationToken: cancellationToken);
        }
        else if (!challenge.TryRestart(codeHash, passwordHash, firstName, lastName, dateOfBirth, gender, DateTimeOffset.UtcNow))
        {
            throw new BusinessException(ErrorCode.REGISTRATION_SEND_LIMIT);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        await contactSenderService.SendOtpAsync(contact, code, cancellationToken);

        return RegistrationChallengeMapper.ToRegistrationResponse(challenge);
    }

    public async Task<RegistrationChallengeResponse> ResendAsync(
        RegistrationResendRequest request,
        CancellationToken cancellationToken = default)
    {
        var challenge = await registrationChallengeRepository.FindAsync(
            item => item.Id == request.ChallengeId,
            includeDetails: false,
            cancellationToken: cancellationToken)
            ?? throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);

        var now = DateTimeOffset.UtcNow;
        var code = OtpCode.Create();

        if (!challenge.TryResend(OtpCode.Hash(code), now))
        {
            throw new BusinessException(ErrorCode.REGISTRATION_RESEND_UNAVAILABLE);
        }

        await contactSenderService.SendOtpAsync(
            new ContactIdentifier(challenge.ContactKind, challenge.Contact),
            code,
            cancellationToken);

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        return RegistrationChallengeMapper.ToRegistrationResponse(challenge);
    }

    public async Task<AuthenticationResponse> VerifyAsync(
        RegistrationVerifyRequest request,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var codeHash = OtpCode.Hash(request.Code);

        var (challenge, now) = await VerifyRegistrationCodeAsync(
            request.ChallengeId,
            codeHash,
            cancellationToken);

        var displayName = $"{challenge.FirstName} {challenge.LastName}";

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);

        if (!challenge.TryConsumeAt(now))
        {
            throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);

        var contact = new ContactIdentifier(
            challenge.ContactKind,
            challenge.Contact);

        var username = await GenerateUsernameAsync(
            challenge.FirstName,
            challenge.LastName,
            cancellationToken);

        var user = new User(
            Guid.NewGuid(),
            contact.Kind == ContactKind.EMAIL ? contact.Value : null,
            username,
            now)
        {
            PasswordHash = challenge.PasswordHash,
            EmailConfirmed = contact.Kind == ContactKind.EMAIL,
            PhoneNumber = contact.Kind == ContactKind.PHONE ? contact.Value : null,
            PhoneNumberConfirmed = contact.Kind == ContactKind.PHONE
        };

        await userAccountService.CreateUserAsync(
            user,
            challenge.DateOfBirth,
            challenge.Gender,
            displayName,
            cancellationToken);

        var issued = await authenticationService.IssueSessionAsync(
            user,
            userAgent,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return issued;
    }

    private async Task<(RegistrationChallenge Challenge, DateTimeOffset VerifiedAtUtc)> VerifyRegistrationCodeAsync(
        Guid challengeId,
        string codeHash,
        CancellationToken cancellationToken)
    {
        var challenge = await registrationChallengeRepository.FindAsync(
            item => item.Id == challengeId,
            includeDetails: false,
            cancellationToken: cancellationToken);

        var now = DateTimeOffset.UtcNow;

        if (challenge is null || !challenge.IsUsableAt(now))
        {
            throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);
        }

        if (!OtpCode.MatchesHash(challenge.CodeHash, codeHash))
        {
            challenge.RegisterFailedAttempt(now);
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);
        }

        return (challenge, now);
    }

    private async Task<string> GenerateUsernameAsync(
        string firstName,
        string lastName,
        CancellationToken cancellationToken)
    {
        var normalizedName = $"{firstName}.{lastName}".Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder();
        foreach (var character in normalizedName)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(character)) builder.Append(char.ToLowerInvariant(character));
            else if (builder.Length > 0 && builder[^1] != '.') builder.Append('.');
        }

        var baseUsername = builder.ToString().Trim('.');
        if (baseUsername.Length < 3) baseUsername = "user";

        for (var suffix = 1; ; suffix++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var suffixText = suffix == 1 ? string.Empty : $".{suffix}";
            var candidate = baseUsername[..Math.Min(baseUsername.Length, 32 - suffixText.Length)] + suffixText;
            if (await userManager.FindByNameAsync(candidate) is null) return candidate;
        }
    }
}
