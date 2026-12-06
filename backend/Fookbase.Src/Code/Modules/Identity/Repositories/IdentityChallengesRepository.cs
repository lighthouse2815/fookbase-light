using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Repositories;

public sealed class IdentityChallengesRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, RegistrationChallenge>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task LockAccountAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM \"AspNetUsers\" WHERE \"Id\" = {userId} FOR UPDATE", cancellationToken);

    internal Task<ContactChangeChallenge?> FindContactChangeAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.ContactChangeChallenges.SingleOrDefaultAsync(item => item.UserId == userId, cancellationToken);

    internal void AddContactChange(ContactChangeChallenge challenge) => dbContext.ContactChangeChallenges.Add(challenge);

    internal Task<RegistrationChallenge?> FindRegistrationChallengeByContactAsync(
        ContactIdentifier contact,
        CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Contact == contact.Value, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<RegistrationChallenge?> FindRegistrationChallengeForUpdateAsync(
        Guid challengeId,
        CancellationToken cancellationToken) =>
        FindAsync(
            item => item.Id == challengeId, includeDetails: false, cancellationToken: cancellationToken);

    internal Task<RegistrationChallenge?> FindRegistrationChallengeAsync(
        Guid challengeId,
        CancellationToken cancellationToken) =>
        dbContext.RegistrationChallenges.AsNoTracking().SingleOrDefaultAsync(
            item => item.Id == challengeId, cancellationToken);

    internal Task<int> IncrementRegistrationAttemptsAsync(
        RegistrationChallenge challenge,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.RegistrationChallenges
            .Where(item => item.Id == challenge.Id && item.ConsumedAtUtc == null && item.ExpiresAtUtc > now &&
                item.FailedAttemptCount < IdentityModuleConstants.Challenges.MaximumFailedAttempts)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.FailedAttemptCount, item => item.FailedAttemptCount + 1), cancellationToken);

    internal Task<int> TryConsumeRegistrationChallengeAsync(
        RegistrationChallenge challenge,
        DateTimeOffset now,
        string codeHash,
        CancellationToken cancellationToken) =>
        dbContext.RegistrationChallenges
            .Where(item => item.Id == challenge.Id && item.ConsumedAtUtc == null && item.ExpiresAtUtc > now &&
                item.FailedAttemptCount < IdentityModuleConstants.Challenges.MaximumFailedAttempts && item.CodeHash == codeHash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ConsumedAtUtc, now), cancellationToken);

    internal Task<PasswordResetOtp?> FindPasswordResetOtpForUpdateAsync(Guid userId, CancellationToken cancellationToken) =>
        dbContext.PasswordResetOtps.SingleOrDefaultAsync(
            item => item.UserId == userId, cancellationToken);

    internal Task<PasswordResetOtp?> FindPasswordResetOtpAsync(
        Guid userId,
        string phoneNumber,
        CancellationToken cancellationToken) =>
        dbContext.PasswordResetOtps.AsNoTracking().SingleOrDefaultAsync(
            item => item.UserId == userId && item.PhoneNumber == phoneNumber, cancellationToken);

    internal Task<int> IncrementPasswordResetAttemptsAsync(
        PasswordResetOtp challenge,
        DateTimeOffset now,
        CancellationToken cancellationToken) =>
        dbContext.PasswordResetOtps
            .Where(item => item.Id == challenge.Id && item.ConsumedAtUtc == null && item.ExpiresAtUtc > now &&
                item.FailedAttemptCount < IdentityModuleConstants.Challenges.MaximumFailedAttempts)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.FailedAttemptCount, item => item.FailedAttemptCount + 1), cancellationToken);

    internal Task<int> TryConsumePasswordResetOtpAsync(
        PasswordResetOtp challenge,
        DateTimeOffset now,
        string codeHash,
        CancellationToken cancellationToken) =>
        dbContext.PasswordResetOtps
            .Where(item => item.Id == challenge.Id && item.ConsumedAtUtc == null && item.ExpiresAtUtc > now &&
                item.FailedAttemptCount < IdentityModuleConstants.Challenges.MaximumFailedAttempts && item.CodeHash == codeHash)
            .ExecuteUpdateAsync(setters => setters.SetProperty(item => item.ConsumedAtUtc, now), cancellationToken);

    internal void AddPasswordResetOtp(PasswordResetOtp item) =>
        dbContext.PasswordResetOtps.Add(item);

    internal void RemovePasswordResetOtp(PasswordResetOtp item) =>
        dbContext.PasswordResetOtps.Remove(item);

    internal Task<bool> ContactExistsAsync(ContactIdentifier contact, CancellationToken cancellationToken) =>
        dbContext.Users.AnyAsync(user => user.PhoneNumber == contact.Value, cancellationToken);
}
