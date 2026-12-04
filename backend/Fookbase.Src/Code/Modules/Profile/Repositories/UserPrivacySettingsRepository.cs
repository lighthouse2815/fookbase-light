using Fookbase.Api.Modules.Profile.Entities;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Profile.Repositories;

public sealed class UserPrivacySettingsRepository(
    IDbContextProvider<FookbaseDbContext> dbContextProvider
) : EfCoreRepository<FookbaseDbContext, UserPrivacySettings>(dbContextProvider)
{
}
