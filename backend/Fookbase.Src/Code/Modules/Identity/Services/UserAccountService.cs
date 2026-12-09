using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Mappers;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Modules.Profile.Services;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class UserAccountService(
    UserManager<User> userManager,
    AuthenticationService authenticationService,
    UserRepository userRepository,
    UserProfileService userProfileService,
    UserPrivacySettingsService userPrivacySettingsService)
{
    // Run inside the caller's transaction so the account and registration can roll back together.
    internal async Task CreateUserAsync(
        User user,
        DateOnly dateOfBirth,
        Gender gender,
        string displayName,
        CancellationToken cancellationToken,
        string? password = null)
    {
        if ((user.Email is { } email &&
             await userRepository.ContactExistsAsync(new ContactIdentifier(ContactKind.EMAIL, email), cancellationToken)) ||
            (user.PhoneNumber is { } phoneNumber &&
             await userRepository.ContactExistsAsync(new ContactIdentifier(ContactKind.PHONE, phoneNumber), cancellationToken)))
        {
            throw new BusinessException(ErrorCode.DUPLICATE_CONTACT);
        }

        IdentityResult result;
        try
        {
            result = password is null
                ? await userManager.CreateAsync(user)
                : await userManager.CreateAsync(user, password);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "EmailIndex" or "PhoneNumberIndex" })
        {
            throw new BusinessException(ErrorCode.DUPLICATE_CONTACT, innerException: exception);
        }

        if (result.Succeeded)
        {
            result = await userManager.AddToRoleAsync(user, IdentityModuleConstants.Roles.User);
        }

        if (!result.Succeeded)
        {
            throw new BusinessException(ErrorCode.REGISTRATION_CREATION_FAILED, UserAccountMapper.ToIdentityErrors(result));
        }

        await userProfileService.EnsureCreatedAsync(user.Id, dateOfBirth, gender, displayName, cancellationToken);
        await userPrivacySettingsService.EnsureCreatedAsync(user.Id, cancellationToken);
    }

    public async Task<AuthenticatedUserResponse> GetCurrentUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var user = await GetActiveUserAsync(userId);

        return UserAccountMapper.ToUserResponse(user, await authenticationService.GetRolesAsync(user));
    }

    internal async Task<User> GetActiveUserAsync(Guid userId)
    {
        var user = await userManager.FindByIdAsync(userId.ToString())
            ?? throw new BusinessException(ErrorCode.USER_NOT_FOUND);

        if (!user.IsActive)
        {
            throw new BusinessException(ErrorCode.ACCOUNT_INACTIVE);
        }

        return user;
    }
}
