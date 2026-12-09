using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class OtpTokenRepository(FookbaseDbContextProvider fookbaseDbContextProvider)
    : EfCoreRepository<FookbaseDbContext, OtpToken>(fookbaseDbContextProvider)
{
    internal Task LockRegistrationContactAsync(string contact, CancellationToken cancellationToken) =>
        fookbaseDbContextProvider.Context.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"otp-registration:{contact}"}, 0))", cancellationToken);

    internal Task<OtpToken?> FindRegistrationForUpdateAsync(string contact, CancellationToken cancellationToken) =>
        fookbaseDbContextProvider.Context.OtpTokens.FromSqlInterpolated($"""
            SELECT * FROM "OtpTokens"
            WHERE "Type" = {(int)OtpTokenType.REGISTRATION} AND "UserId" IS NULL AND "Contact" = {contact}
            FOR UPDATE
            """).SingleOrDefaultAsync(cancellationToken);

    internal Task<OtpToken?> FindRegistrationForUpdateAsync(Guid challengeId, CancellationToken cancellationToken) =>
        fookbaseDbContextProvider.Context.OtpTokens.FromSqlInterpolated($"""
            SELECT * FROM "OtpTokens"
            WHERE "Type" = {(int)OtpTokenType.REGISTRATION} AND "UserId" IS NULL AND "Id" = {challengeId}
            FOR UPDATE
            """).SingleOrDefaultAsync(cancellationToken);

    internal Task<OtpToken?> FindPhoneTokenAsync(Guid userId, CancellationToken cancellationToken) =>
        FindAsync(token => token.UserId == userId && !EF.Functions.Like(token.Contact, "%@%"),
            includeDetails: false, cancellationToken: cancellationToken);

    internal Task<OtpToken?> FindAccountTokenAsync(Guid userId, Guid otpId, CancellationToken cancellationToken) =>
        FindAsync(token => token.UserId == userId && token.Id == otpId,
            includeDetails: false, cancellationToken: cancellationToken);

    internal Task<List<OtpToken>> ListAccountTokensAsync(Guid userId, CancellationToken cancellationToken) =>
        GetListAsync(token => token.UserId == userId, includeDetails: false, cancellationToken: cancellationToken);
}
