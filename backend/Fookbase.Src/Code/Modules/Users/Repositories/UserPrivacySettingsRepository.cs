using Fookbase.Api.Modules.Users.Entities;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Users.Repositories;

public sealed class UserPrivacySettingsRepository(
    IDbContextProvider<FookbaseDbContext> dbContextProvider
) : EfCoreRepository<FookbaseDbContext, UserPrivacySettings>(dbContextProvider)
{
}
