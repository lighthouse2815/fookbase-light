using Fookbase.Api.Modules.Identity.Entities;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class PasswordResetOtpRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, PasswordResetOtp>(fookbaseDbContextProvider)
{
}
