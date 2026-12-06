using Fookbase.Api.Modules.Admin.Mappers;
using Fookbase.Api.Modules.Admin.Repositories;
using Fookbase.Api.Modules.Admin.DTOs.Responses;
using Fookbase.Api.Shared.ErrorHandling;
using Fookbase.Api.Modules.Identity.DTOs.Responses;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Profile.Common;
using Fookbase.Api.Modules.Profile.Repositories;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class AdministrationService(
    AdminRepository adminRepository,
    UserProfileRepository userProfileRepository,
    UserManager<User> userManager)
{
    public Task<int> CountUsersAsync(CancellationToken cancellationToken = default) =>
        adminRepository.CountUsersAsync(cancellationToken);

    public Task<int> CountActiveUsersAsync(CancellationToken cancellationToken = default) =>
        adminRepository.CountActiveUsersAsync(cancellationToken);

    public async Task<PagedResponse<AdminUserResponse>> SearchUsersAsync(
        string? query,
        int offset,
        int limit,
        CancellationToken cancellationToken = default)
    {
        var normalizedQuery = query?.Trim().ToLowerInvariant();
        var users = adminRepository.QueryUsers();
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
            : await adminRepository.LoadModerationStatesAsync(userIds, cancellationToken);
        var rolesByUserId = userIds.Length == 0
            ? new Dictionary<Guid, string[]>()
            : (await (
                from userRole in adminRepository.QueryUserRoles()
                join role in adminRepository.QueryRoles() on userRole.RoleId equals role.Id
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
        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync(userIds, cancellationToken);
        var responses = items
            .Select(user => AdminMapper.ToUserResponse(
                user,
                rolesByUserId.GetValueOrDefault(user.Id, []),
                profiles.GetValueOrDefault(user.Id)?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar(),
                moderationStates.GetValueOrDefault(user.Id)))
            .ToArray();

        return new PagedResponse<AdminUserResponse>(responses, offset, limit, total);
    }

    public async Task<AdminUserResponse> UpdateUserStatusAsync(
        Guid actorUserId,
        Guid userId,
        bool isActive,
        CancellationToken cancellationToken = default)
    {
        if (actorUserId == userId)
        {
            throw new BusinessException(ErrorCode.ADMIN_ACTION_FORBIDDEN with { Message = "Quản trị viên không thể thay đổi trạng thái tài khoản của chính mình." });
        }

        var user = await userManager.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            throw new BusinessException(ErrorCode.USER_NOT_FOUND with { Message = "Không tìm thấy tài khoản." });
        }

        if (await userManager.IsInRoleAsync(user, IdentityModuleConstants.Roles.Admin))
        {
            throw new BusinessException(ErrorCode.ADMIN_ACTION_FORBIDDEN with { Message = "Không thể vô hiệu hóa tài khoản quản trị viên bằng thao tác này." });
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
                throw new BusinessException(ErrorCode.USER_UPDATE_FAILED);
            }
        }

        var profiles = await userProfileRepository.LoadAuthorIdentitiesAsync([user.Id], cancellationToken);
        var response = AdminMapper.ToUserResponse(
            user,
            (await userManager.GetRolesAsync(user)).Order(StringComparer.OrdinalIgnoreCase).ToArray(),
            profiles.GetValueOrDefault(user.Id)?.AvatarUrl ?? ProfileImageUrls.DefaultAvatar());
        return response;
    }
}
