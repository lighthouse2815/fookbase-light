using System.Globalization;
using System.Text;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Config;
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
    OtpTokenRepository otpTokenRepository,
    ContactSenderService contactSenderService,
    AuthenticationService authenticationService,
    JwtOptions jwtOptions)
{
    public async Task<RegistrationChallengeResponse> StartAsync(
        RegistrationStartRequest request,
        CancellationToken cancellationToken = default)
    {
        var contact = ContactIdentifier.Parse(request.Contact);

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        await otpTokenRepository.LockRegistrationContactAsync(contact.Value, cancellationToken);
        var existingToken = await otpTokenRepository.FindRegistrationForUpdateAsync(contact.Value, cancellationToken);

        if (await userRepository.ContactExistsAsync(contact, cancellationToken))
        {
            throw new BusinessException(ErrorCode.DUPLICATE_CONTACT);
        }

        var now = DateTimeOffset.UtcNow;
        var token = existingToken ?? new OtpToken(null, now);
        var code = OtpCode.Create();
        var codeHash = HashCode(token.Id, contact.Value, code);
        if (!token.TryIssue(OtpTokenType.REGISTRATION, contact.Value, codeHash, now))
        {
            throw new BusinessException(ErrorCode.REGISTRATION_SEND_LIMIT);
        }

        if (existingToken is null)
        {
            await otpTokenRepository.InsertAsync(token, cancellationToken: cancellationToken);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await contactSenderService.SendOtpAsync(contact, code, cancellationToken);

        return RegistrationChallengeMapper.ToRegistrationResponse(token);
    }

    public async Task<RegistrationChallengeResponse> ResendAsync(
        RegistrationResendRequest request,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var token = await otpTokenRepository.FindRegistrationForUpdateAsync(request.ChallengeId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);

        var now = DateTimeOffset.UtcNow;
        var code = OtpCode.Create();

        if (!token.TryResend(HashCode(token.Id, token.Contact, code), now))
        {
            throw new BusinessException(ErrorCode.REGISTRATION_RESEND_UNAVAILABLE);
        }

        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await contactSenderService.SendOtpAsync(ContactIdentifier.Parse(token.Contact), code, cancellationToken);

        return RegistrationChallengeMapper.ToRegistrationResponse(token);
    }

    public async Task<AuthenticationResponse> VerifyAsync(
        RegistrationVerifyRequest request,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        var token = await otpTokenRepository.FindRegistrationForUpdateAsync(request.ChallengeId, cancellationToken)
            ?? throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);

        var now = DateTimeOffset.UtcNow;
        var codeHash = HashCode(token.Id, token.Contact, request.Code);

        if (!token.TryConsume(OtpTokenType.REGISTRATION, token.Contact, codeHash, now))
        {
            await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            throw new BusinessException(ErrorCode.INVALID_REGISTRATION_CODE);
        }

        var firstName = request.FirstName.Trim();
        var lastName = request.LastName.Trim();
        var displayName = $"{firstName} {lastName}";
        var contact = ContactIdentifier.Parse(token.Contact);
        var username = await GenerateUsernameAsync(firstName, lastName, cancellationToken);

        var user = new User(
            Guid.NewGuid(),
            contact.Kind == ContactKind.EMAIL ? contact.Value : null,
            username,
            now)
        {
            EmailConfirmed = contact.Kind == ContactKind.EMAIL,
            PhoneNumber = contact.Kind == ContactKind.PHONE ? contact.Value : null,
            PhoneNumberConfirmed = contact.Kind == ContactKind.PHONE
        };

        await userAccountService.CreateUserAsync(
            user,
            request.DateOfBirth!.Value,
            request.Gender!.Value,
            displayName,
            cancellationToken,
            password: request.Password);

        var issued = await authenticationService.IssueSessionAsync(
            user,
            userAgent,
            cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return issued;
    }

    private string HashCode(Guid tokenId, string contact, string code) =>
        OtpCode.Hash($"registration-otp:{tokenId:N}:{contact}:{code}", jwtOptions.SigningKey);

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
