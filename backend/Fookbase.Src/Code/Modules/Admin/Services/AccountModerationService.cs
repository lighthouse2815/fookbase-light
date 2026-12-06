using Fookbase.Api.Modules.Admin.Repositories;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class AccountModerationService(AdminRepository adminRepository)
{
    public async Task<bool> IsUnavailableAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var state = await adminRepository.FindModerationStateAsync(userId, cancellationToken);
        return state is not null && (state.IsDisabled || state.IsSuspendedAt(DateTimeOffset.UtcNow));
    }
}
