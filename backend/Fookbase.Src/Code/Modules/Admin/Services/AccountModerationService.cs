using Fookbase.Api.Modules.Admin.Repositories;

namespace Fookbase.Api.Modules.Admin.Services;

public sealed class AccountModerationService(AdminRepository repository, TimeProvider timeProvider)
{
    public async Task<bool> IsUnavailableAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var state = await repository.FindModerationStateAsync(userId, cancellationToken);
        return state is not null && (state.IsDisabled || state.IsSuspendedAt(timeProvider.GetUtcNow()));
    }
}
