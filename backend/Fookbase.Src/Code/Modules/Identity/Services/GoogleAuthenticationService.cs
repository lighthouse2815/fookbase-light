using Fookbase.Api.Modules.Identity.Repositories;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Config;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.DTOs.Requests;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Volo.Abp.Domain.Repositories;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed record GoogleCompletionResult(string Code, string? Mode, string? Email = null);

public sealed class GoogleAuthenticationService(
    UserManager<User> userManager,
    UserAccountService userAccountService,
    ExternalLoginTicketRepository externalLoginTicketRepository,
    FookbaseUnitOfWork fookbaseUnitOfWork,
    AuthenticationService authenticationService,
    GoogleAuthenticationOptions googleAuthenticationOptions,
    IDataProtectionProvider dataProtectionProvider)
{
    private const string RegistrationCodePrefix = "register.";

    internal string RequireSupportedWebClient(string? client)
    {
        if (!googleAuthenticationOptions.Enabled)
        {
            throw new BusinessException(ErrorCode.GOOGLE_UNAVAILABLE);
        }

        return client is IdentityModuleConstants.ExternalLogin.Clients.Web or IdentityModuleConstants.ExternalLogin.Clients.ZolaLight
            ? client
            : throw new BusinessException(ErrorCode.INVALID_GOOGLE_CLIENT);
    }

    public async Task<GoogleCompletionResult> CreateCompletionAsync(
        string client,
        string providerKey,
        string email,
        bool emailVerified,
        CancellationToken cancellationToken = default)
    {
        if (!emailVerified || string.IsNullOrWhiteSpace(providerKey) || string.IsNullOrWhiteSpace(email))
        {
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_IDENTITY);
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

        var now = DateTimeOffset.UtcNow;
        if (!IdentityInputValidator.IsOldEnoughToRegister(birthDate))
        {
            throw InvalidRegistrationField(
                "dateOfBirth",
                $"Bạn phải đủ {IdentityModuleConstants.Challenges.MinimumRegistrationAge} tuổi để tạo tài khoản.");
        }

        if (!IdentityInputValidator.TryParseGender(gender, out var profileGender))
        {
            throw InvalidRegistrationField("gender", "Vui lòng chọn giới tính hoặc Không muốn tiết lộ.");
        }

        await using var transaction = await fookbaseUnitOfWork.BeginTransactionAsync(cancellationToken);
        if (await userManager.FindByLoginAsync(IdentityModuleConstants.ExternalLogin.GoogleScheme, registration.ProviderKey) is not null)
        {
            throw new BusinessException(ErrorCode.GOOGLE_REGISTRATION_CONFLICT);
        }

        try
        {
            var username = await GenerateUsernameAsync(registration.Email, cancellationToken);
            var user = new User(registration.UserId, registration.Email, username, now)
            {
                EmailConfirmed = true
            };
            await userAccountService.CreateUserAsync(
                user,
                birthDate,
                profileGender,
                username,
                cancellationToken);

            var addLogin = await userManager.AddLoginAsync(user, new UserLoginInfo(
                IdentityModuleConstants.ExternalLogin.GoogleScheme,
                registration.ProviderKey,
                IdentityModuleConstants.ExternalLogin.GoogleScheme));
            if (!addLogin.Succeeded)
            {
                throw new BusinessException(ErrorCode.GOOGLE_REGISTRATION_CONFLICT);
            }

            var result = await authenticationService.IssueSessionAsync(user, userAgent, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (BusinessException exception) when (exception.Error.Code == ErrorCode.DUPLICATE_CONTACT.Code ||
            exception.Error.Code == ErrorCode.REGISTRATION_CREATION_FAILED.Code)
        {
            throw new BusinessException(ErrorCode.GOOGLE_REGISTRATION_CONFLICT, innerException: exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new BusinessException(ErrorCode.GOOGLE_REGISTRATION_CONFLICT);
        }
    }

    public Task<LoginResponse> ExchangeAsync(
        GoogleCompletionRequest request,
        string? userAgent,
        CancellationToken cancellationToken = default) =>
        ExchangeAsync(
            request.Code,
            RequireSupportedWebClient(request.Client),
            request.DateOfBirth,
            request.Gender,
            userAgent,
            cancellationToken);

    public async Task<LoginResponse> ExchangeAsync(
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
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_COMPLETION);
        }

        if (!await TryConsumeCompletionAsync(completion, cancellationToken))
        {
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_COMPLETION);
        }

        var user = await userManager.FindByIdAsync(completion.UserId.ToString());
        return await authenticationService.CompleteLoginAsync(user, userAgent, cancellationToken);
    }

    public Task<LoginResponse> LinkExistingAsync(
        GoogleLinkRequest request,
        string? userAgent,
        CancellationToken cancellationToken = default) =>
        LinkExistingAsync(
            request.Code,
            RequireSupportedWebClient(request.Client),
            request.Password,
            userAgent,
            cancellationToken);

    public async Task<LoginResponse> LinkExistingAsync(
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
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_COMPLETION);
        }

        var user = await authenticationService.ValidateLoginUserAsync(
            await userManager.FindByIdAsync(completion.UserId.ToString()));

        if (!await userManager.CheckPasswordAsync(user, password))
        {
            await userManager.AccessFailedAsync(user);
            throw new BusinessException(ErrorCode.INVALID_CREDENTIALS with { Message = "Email hoặc mật khẩu không đúng." });
        }

        await userManager.ResetAccessFailedCountAsync(user);
        if (!await TryConsumeCompletionAsync(completion, cancellationToken))
        {
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_COMPLETION);
        }

        if (user.TwoFactorEnabled)
        {
            return await authenticationService.CompleteLoginAsync(
                user,
                userAgent,
                cancellationToken,
                pendingExternalProvider: IdentityModuleConstants.ExternalLogin.GoogleScheme,
                pendingExternalProviderKey: completion.ProviderKey);
        }

        var addLogin = await userManager.AddLoginAsync(user, new UserLoginInfo(
            IdentityModuleConstants.ExternalLogin.GoogleScheme,
            completion.ProviderKey,
            IdentityModuleConstants.ExternalLogin.GoogleScheme));
        if (!addLogin.Succeeded)
        {
            throw new BusinessException(ErrorCode.GOOGLE_LINK_FAILED);
        }

        return await authenticationService.CompleteLoginAsync(user, userAgent, cancellationToken);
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
            DateTimeOffset.UtcNow);
        await externalLoginTicketRepository.InsertAsync(completion, cancellationToken: cancellationToken);
        await fookbaseUnitOfWork.SaveChangesAsync(cancellationToken);
        return purpose == ExternalLoginTicketPurpose.LINK_EXISTING
            ? new GoogleCompletionResult(rawCode, "link", email)
            : new GoogleCompletionResult(rawCode, null);
    }

    private GoogleRegistration ReadRegistration(string code, string client)
    {
        if (code.Length > 4096)
        {
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_COMPLETION);
        }

        try
        {
            var payload = RegistrationProtector(client).Unprotect(code[RegistrationCodePrefix.Length..]);
            return JsonSerializer.Deserialize<GoogleRegistration>(payload) ?? throw new BusinessException(ErrorCode.INVALID_GOOGLE_COMPLETION);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException or JsonException)
        {
            throw new BusinessException(ErrorCode.INVALID_GOOGLE_COMPLETION);
        }
    }

    private ITimeLimitedDataProtector RegistrationProtector(string client) =>
        dataProtectionProvider.CreateProtector("Fookbase.GoogleRegistration.v1", client).ToTimeLimitedDataProtector();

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
        using var completionTicketWithoutTracking = externalLoginTicketRepository.DisableTracking();
        var completion = await externalLoginTicketRepository.FindByCodeAsync(hash, client, purpose, cancellationToken);
        if (completion is null || !completion.IsUsableAt(DateTimeOffset.UtcNow))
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
        var now = DateTimeOffset.UtcNow;
        return await externalLoginTicketRepository.TryConsumeCompletionTicketAsync(completion, now, cancellationToken) == 1;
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

    private static BusinessException InvalidRegistrationField(string field, string message) =>
        new(ErrorCode.VALIDATION_FAILED with { Message = message },
            new Dictionary<string, string[]> { [field] = [message] });

    private sealed record GoogleRegistration(Guid UserId, string ProviderKey, string Email);
}
