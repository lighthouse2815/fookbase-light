using Fookbase.Api.Modules.Admin.Repositories;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class AccountModerationService(AdminRepository adminRepository)
{
    public Task<bool> IsUnavailableAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        return adminRepository.QueryUsers().AnyAsync(user => user.Id == userId &&
            (user.ModerationDisabledAtUtc.HasValue || user.SuspendedUntilUtc > now), cancellationToken);
    }
}
