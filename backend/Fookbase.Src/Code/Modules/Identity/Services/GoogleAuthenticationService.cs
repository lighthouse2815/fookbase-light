using Fookbase.Api.Modules.Identity.Repositories;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fookbase.Api.Modules.Admin.Services;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Profile.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed record GoogleCompletionResult(string Code, string? Mode, string? Email = null);

public sealed class GoogleAuthenticationService(
    UserManager<User> userManager,
    IdentityRepository repository,
    FookbaseUnitOfWork unitOfWork,
    UserProfileService userProfileService,
    UserPrivacySettingsService privacySettingsService,
    AuthenticationService authenticationService,
    AccountModerationService accountModerationService,
    IDataProtectionProvider protectionProvider,
    TimeProvider timeProvider)
{
    private const string RegistrationCodePrefix = "register.";

    public async Task<GoogleCompletionResult> CreateCompletionAsync(
        string client,
        string providerKey,
        string email,
        bool emailVerified,
        CancellationToken cancellationToken = default)
    {
        if (!emailVerified || string.IsNullOrWhiteSpace(providerKey) || string.IsNullOrWhiteSpace(email))
        {
            throw Failure("invalid_google_identity", "The Google identity is invalid.");
        }

        var normalizedEmail = email.Trim();
        var linkedUser = await userManager.FindByLoginAsync(IdentityModuleConstants.ExternalLogin.GoogleScheme, providerKey);
        if (linkedUser is not null)
        {
            return await CreateCompletionAsync(
                ExternalLoginTicketPurpose.ISSUE_SESSION,
                client,
                providerKey,
                normalizedEmail,
                linkedUser.Id,
                cancellationToken);
        }

        var existingUser = await userManager.FindByEmailAsync(normalizedEmail);
        if (existingUser is not null)
        {
            return await CreateCompletionAsync(
                ExternalLoginTicketPurpose.LINK_EXISTING,
                client,
                providerKey,
                normalizedEmail,
                existingUser.Id,
                cancellationToken);
        }

        var registration = new GoogleRegistration(Guid.NewGuid(), providerKey, normalizedEmail);
        var code = RegistrationProtector(client).Protect(JsonSerializer.Serialize(registration), TimeSpan.FromMinutes(5));
        return new GoogleCompletionResult(RegistrationCodePrefix + code, "register");
    }

    private async Task<AuthenticationResponse> RegisterAsync(
        string code,
        string client,
        DateOnly? dateOfBirth,
        string? gender,
        string? userAgent,
        CancellationToken cancellationToken)
    {
        var registration = ReadRegistration(code, client);
        if (dateOfBirth is not { } birthDate)
        {
            throw InvalidRegistrationField("dateOfBirth", "Ngày sinh là bắt buộc.");
        }

        var now = timeProvider.GetUtcNow();
        if (!IdentityInputValidator.IsOldEnoughToRegister(birthDate, now))
        {
            throw InvalidRegistrationField(
                "dateOfBirth",
                $"Bạn phải đủ {IdentityModuleConstants.Challenges.MinimumRegistrationAge} tuổi để tạo tài khoản.");
        }

        if (!IdentityInputValidator.TryParseGender(gender, out var profileGender))
        {
            throw InvalidRegistrationField("gender", "Vui lòng chọn giới tính hoặc Không muốn tiết lộ.");
        }

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        if (await userManager.FindByLoginAsync(IdentityModuleConstants.ExternalLogin.GoogleScheme, registration.ProviderKey) is not null ||
            await userManager.FindByEmailAsync(registration.Email) is not null)
        {
            throw RegistrationConflict();
        }

        try
        {
            var username = await GenerateUsernameAsync(registration.Email, cancellationToken);
            var user = new User(registration.UserId, registration.Email, username, now)
            {
                EmailConfirmed = true
            };
            var createUser = await authenticationService.CreateUserWithDefaultRoleAsync(user);
            if (!createUser.Succeeded)
            {
                throw RegistrationConflict();
            }

            await userProfileService.EnsureCreatedAsync(
                user.Id, username, birthDate, profileGender, cancellationToken: cancellationToken);
            await privacySettingsService.EnsureCreatedAsync(user.Id, cancellationToken);
            var addLogin = await userManager.AddLoginAsync(user, new UserLoginInfo(
                IdentityModuleConstants.ExternalLogin.GoogleScheme,
                registration.ProviderKey,
                IdentityModuleConstants.ExternalLogin.GoogleScheme));
            if (!addLogin.Succeeded)
            {
                throw RegistrationConflict();
            }

            var result = await authenticationService.IssueSessionAsync(user, userAgent, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw RegistrationConflict();
        }
    }

    public async Task<object> ExchangeAsync(
        string code,
        string client,
        DateOnly? dateOfBirth,
        string? gender,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        if (code.StartsWith(RegistrationCodePrefix, StringComparison.Ordinal))
        {
            return await RegisterAsync(code, client, dateOfBirth, gender, userAgent, cancellationToken);
        }

        var completion = await FindUsableCompletionAsync(code, client, ExternalLoginTicketPurpose.ISSUE_SESSION, cancellationToken);
        if (completion is null)
        {
            throw InvalidCompletion();
        }

        if (!await TryConsumeCompletionAsync(completion, cancellationToken))
        {
            throw InvalidCompletion();
        }

        var user = await userManager.FindByIdAsync(completion.UserId.ToString());
        return user is null
            ? throw InvalidCompletion()
            : await authenticationService.CompleteExternalLoginAsync(
                user,
                userAgent,
                cancellationToken: cancellationToken);
    }

    public async Task<object> LinkExistingAsync(
        string code,
        string client,
        string password,
        string? userAgent,
        CancellationToken cancellationToken = default)
    {
        var completion = await FindUsableCompletionAsync(
            code,
            client,
            ExternalLoginTicketPurpose.LINK_EXISTING,
            cancellationToken);
        if (completion is null)
        {
            throw InvalidCompletion();
        }

        var user = await userManager.FindByIdAsync(completion.UserId.ToString());
        if (user is null || !user.IsActive || await userManager.IsLockedOutAsync(user) ||
            await accountModerationService.IsUnavailableAsync(user.Id, cancellationToken))
        {
            throw InvalidCompletion();
        }

        if (!await userManager.CheckPasswordAsync(user, password))
        {
            await userManager.AccessFailedAsync(user);
            throw Failure(ErrorCode.INVALID_CREDENTIALS, "The email or password is invalid.");
        }

        await userManager.ResetAccessFailedCountAsync(user);
        if (!await TryConsumeCompletionAsync(completion, cancellationToken))
        {
            throw InvalidCompletion();
        }

        if (user.TwoFactorEnabled)
        {
            return await authenticationService.CompleteExternalLoginAsync(
                user,
                userAgent,
                IdentityModuleConstants.ExternalLogin.GoogleScheme,
                completion.ProviderKey,
                cancellationToken);
        }

        var addLogin = await userManager.AddLoginAsync(user, new UserLoginInfo(
            IdentityModuleConstants.ExternalLogin.GoogleScheme,
            completion.ProviderKey,
            IdentityModuleConstants.ExternalLogin.GoogleScheme));
        if (!addLogin.Succeeded)
        {
            throw Failure("google_link_failed", "The Google account could not be linked.");
        }

        return await authenticationService.CompleteExternalLoginAsync(
            user,
            userAgent,
            cancellationToken: cancellationToken);
    }

    private async Task<GoogleCompletionResult> CreateCompletionAsync(
        ExternalLoginTicketPurpose purpose,
        string client,
        string providerKey,
        string email,
        Guid userId,
        CancellationToken cancellationToken)
    {
        var rawCode = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var codeHash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rawCode)));
        var completion = new ExternalLoginTicket(
            codeHash,
            purpose,
            client,
            IdentityModuleConstants.ExternalLogin.GoogleScheme,
            providerKey,
            email,
            userId,
            timeProvider.GetUtcNow());
        repository.AddExternalLoginTicket(completion);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return purpose == ExternalLoginTicketPurpose.LINK_EXISTING
            ? new GoogleCompletionResult(rawCode, "link", email)
            : new GoogleCompletionResult(rawCode, null);
    }

    private GoogleRegistration ReadRegistration(string code, string client)
    {
        if (code.Length > 4096)
        {
            throw InvalidCompletion();
        }

        try
        {
            var payload = RegistrationProtector(client).Unprotect(code[RegistrationCodePrefix.Length..]);
            return JsonSerializer.Deserialize<GoogleRegistration>(payload) ?? throw InvalidCompletion();
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or JsonException)
        {
            throw InvalidCompletion();
        }
    }

    private ITimeLimitedDataProtector RegistrationProtector(string client) =>
        protectionProvider.CreateProtector("Fookbase.GoogleRegistration.v1", client).ToTimeLimitedDataProtector();

    private async Task<ExternalLoginTicket?> FindUsableCompletionAsync(
        string code,
        string client,
        ExternalLoginTicketPurpose purpose,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(client))
        {
            return null;
        }

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
        var completion = await repository.FindCompletionTicketAsync(hash, client, purpose, cancellationToken);
        if (completion is null || !completion.IsUsableAt(timeProvider.GetUtcNow()))
        {
            return null;
        }

        return CryptographicOperations.FixedTimeEquals(
            Convert.FromHexString(completion.CodeHash),
            Convert.FromHexString(hash))
            ? completion
            : null;
    }

    private async Task<bool> TryConsumeCompletionAsync(
        ExternalLoginTicket completion,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return await repository.TryConsumeCompletionTicketAsync(completion, now, cancellationToken) == 1;
    }

    private async Task<string> GenerateUsernameAsync(string email, CancellationToken cancellationToken)
    {
        var localPart = email.Split('@')[0].ToLowerInvariant();
        var sanitized = new string(localPart.Where(character =>
            char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-').ToArray())
            .Trim('.', '_', '-');
        var baseUsername = sanitized.Length < 3 ? "google-user" : sanitized[..Math.Min(sanitized.Length, 28)];

        for (var suffix = 1; ; suffix++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var candidate = suffix == 1 ? baseUsername : $"{baseUsername[..Math.Min(baseUsername.Length, 32 - suffix.ToString().Length - 1)]}-{suffix}";
            if (await userManager.FindByNameAsync(candidate) is null)
            {
                return candidate;
            }
        }
    }

    private static BusinessException Failure(string code, string message) =>
        new BusinessException(new ApplicationError(code, message, ApplicationErrorType.UNAUTHORIZED));

    private static BusinessException InvalidCompletion() =>
        Failure("invalid_google_completion", "The Google sign-in could not be completed.");

    private static BusinessException InvalidRegistrationField(string field, string message) =>
        new(new ApplicationError(ErrorCode.VALIDATION_FAILED, message, ApplicationErrorType.VALIDATION,
            new Dictionary<string, string[]> { [field] = [message] }));

    private static BusinessException RegistrationConflict() =>
        new(new ApplicationError("google_registration_conflict", "Hãy bắt đầu lại với Google để tiếp tục.", ApplicationErrorType.CONFLICT));

    private sealed record GoogleRegistration(Guid UserId, string ProviderKey, string Email);
}
