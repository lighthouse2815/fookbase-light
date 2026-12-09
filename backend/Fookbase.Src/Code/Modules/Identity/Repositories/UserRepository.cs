using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class UserRepository(FookbaseDbContext dbContext, UserManager<User> userManager)
{
    internal Task<User?> FindByIdentifierAsync(ContactIdentifier contact, CancellationToken cancellationToken) =>
        contact.Kind == ContactKind.EMAIL
            ? userManager.FindByEmailAsync(contact.Value)
            : dbContext.Users.SingleOrDefaultAsync(user => user.PhoneNumber == contact.Value, cancellationToken);

    internal async Task<bool> ContactExistsAsync(ContactIdentifier contact, CancellationToken cancellationToken) =>
        contact.Kind == ContactKind.EMAIL
            ? await userManager.FindByEmailAsync(contact.Value) is not null
            : await userManager.Users.AnyAsync(user => user.PhoneNumber == contact.Value, cancellationToken);

    internal Task<User?> FindActivePhoneAccountForUpdateAsync(string phoneNumber, CancellationToken cancellationToken) =>
        dbContext.Users.FromSqlInterpolated($"""
            SELECT * FROM "AspNetUsers"
            WHERE "PhoneNumber" = {phoneNumber} AND "IsActive"
            FOR UPDATE
            """).SingleOrDefaultAsync(cancellationToken);

    internal Task LockAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {userId} FOR UPDATE", cancellationToken);
}
