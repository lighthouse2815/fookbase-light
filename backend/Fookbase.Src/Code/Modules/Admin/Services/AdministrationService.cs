using Fookbase.Api.Modules.Admin.Mappers;
using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Shared.Common;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class AdministrationService(
    AdminRepository repository,
    UserProfileRepository userProfiles,
    UserManager<User> userManager)
{
    public Task<int> CountUsersAsync(CancellationToken cancellationToken = default) =>
        repository.CountUsersAsync(cancellationToken);

    public Task<int> CountActiveUsersAsync(CancellationToken cancellationToken = default) =>
        repository.CountActiveUsersAsync(cancellationToken);

    public async Task<ApplicationResult<PagedResponse<AdminUserResponse>>> SearchUsersAsync(
        string? query,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var normalizedQuery = query?.Trim().ToLowerInvariant();
        var users = repository.QueryUsers();
        if (!string.IsNullOrWhiteSpace(normalizedQuery))
        {
            users = users.Where(user =>
                user.Email!.ToLower().Contains(normalizedQuery) ||
                user.UserName!.ToLower().Contains(normalizedQuery));
        }

        var total = await users.CountAsync(cancellationToken);
        var items = await users
            .OrderByDescending(user => user.CreatedAt)
            .ThenBy(user => user.Id)
            .Skip(offset)
            .Take(limit)
            .ToListAsync(cancellationToken);
        var userIds = items.Select(user => user.Id).ToArray();
        var moderationStates = userIds.Length == 0
            ? new Dictionary<Guid, Fookbase.Api.Modules.Admin.Entities.UserModerationState>()
            : await repository.LoadModerationStatesAsync(userIds, cancellationToken);
        var rolesByUserId = userIds.Length == 0
            ? new Dictionary<Guid, string[]>()
            : (await (
                from userRole in repository.QueryUserRoles()
                join role in repository.QueryRoles() on userRole.RoleId equals role.Id
                where userIds.Contains(userRole.UserId)
                orderby role.Name
                select new { userRole.UserId, RoleName = role.Name! })
                .ToListAsync(cancellationToken))
                .GroupBy(item => item.UserId)
                .ToDictionary(
                    group => group.Key,
                    group => group
                        .Select(item => item.RoleName)
                        .Order(StringComparer.OrdinalIgnoreCase)
                        .ToArray());
        var profiles = await userProfiles.LoadAuthorIdentitiesAsync(userIds, cancellationToken);
        var responses = items
            .Select(user => AdminMapper.ToUserResponse(
                user,
                rolesByUserId.GetValueOrDefault(user.Id, []),
                profiles.GetValueOrDefault(user.Id)?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar(),
                moderationStates.GetValueOrDefault(user.Id)))
            .ToArray();

        return ApplicationResult<PagedResponse<AdminUserResponse>>.Success(
            new PagedResponse<AdminUserResponse>(responses, offset, limit, total));
    }

    public async Task<ApplicationResult<AdminUserResponse>> UpdateUserStatusAsync(
        Guid actorUserId,
        Guid userId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == userId)
        {
            return ApplicationResult<AdminUserResponse>.Failure(Forbidden(
                "Administrators cannot change their own account status."));
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return ApplicationResult<AdminUserResponse>.Failure(NotFound("The user was not found."));
        }

        if (await userManager.IsInRoleAsync(user, IdentityModuleConstants.Roles.Admin))
        {
            return ApplicationResult<AdminUserResponse>.Failure(Forbidden(
                "Administrator accounts cannot be disabled through this endpoint."));
        }

        if (user.IsActive != isActive)
        {
            if (isActive)
            {
                user.Enable();
            }
            else
            {
                user.Disable();
            }

            var update = await userManager.UpdateAsync(user);
            if (!update.Succeeded)
            {
                return ApplicationResult<AdminUserResponse>.Failure(new ApplicationError(
                    "user_update_failed",
                    "The account status could not be updated.",
                    ApplicationErrorType.CONFLICT));
            }
        }

        var profiles = await userProfiles.LoadAuthorIdentitiesAsync([user.Id], cancellationToken);
        var response = AdminMapper.ToUserResponse(
            user,
            (await userManager.GetRolesAsync(user)).Order(StringComparer.OrdinalIgnoreCase).ToArray(),
            profiles.GetValueOrDefault(user.Id)?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar());
        return ApplicationResult<AdminUserResponse>.Success(response);
    }

    private static ApplicationError Forbidden(string message) =>
        new("admin_action_forbidden", message, ApplicationErrorType.FORBIDDEN);

    private static ApplicationError NotFound(string message) =>
        new("user_not_found", message, ApplicationErrorType.NOT_FOUND);
}
