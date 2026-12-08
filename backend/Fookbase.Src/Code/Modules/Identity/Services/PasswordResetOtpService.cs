using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Repositories;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class PasswordResetOtpService(PasswordResetOtpRepository passwordResetOtpRepository)
{
    internal async Task<string?> IssueAsync(
        Guid userId,
        string phoneNumber,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var otp = await passwordResetOtpRepository.FindAsync(
            item => item.UserId == userId,
            includeDetails: false,
            cancellationToken: cancellationToken)
        ?? await passwordResetOtpRepository.InsertAsync(
            new PasswordResetOtp(userId, now),
            cancellationToken: cancellationToken);

        var code = OtpCode.Create();
        return otp.TryIssue(phoneNumber, OtpCode.Hash(code), now) ? code : null;
    }

    internal async Task<bool> TryConsumeAsync(
        Guid userId,
        string phoneNumber,
        string code,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var otp = await passwordResetOtpRepository.FindAsync(
            item => item.UserId == userId,
            includeDetails: false,
            cancellationToken: cancellationToken);

        return otp is not null && otp.TryConsume(phoneNumber, OtpCode.Hash(code), now);
    }
}
