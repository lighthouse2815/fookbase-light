using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Config;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Repositories;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class PasswordResetOtpService(
    OtpTokenRepository otpTokenRepository,
    JwtOptions jwtOptions)
{
    internal async Task<string?> IssueAsync(
        User user,
        string phoneNumber,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var code = OtpCode.Create();
        var codeHash = HashCode(user, phoneNumber, code);
        var existingToken = await otpTokenRepository.FindPhoneTokenAsync(user.Id, cancellationToken);
        var otp = existingToken ?? new OtpToken(user.Id, now);

        if (!otp.TryIssue(OtpTokenType.PASSWORD_RESET, phoneNumber, codeHash, now)) return null;

        if (existingToken is null)
        {
            await otpTokenRepository.InsertAsync(otp, cancellationToken: cancellationToken);
        }

        return code;
    }

    internal async Task<bool> TryConsumeAsync(
        User user,
        string phoneNumber,
        string code,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var otp = await otpTokenRepository.FindPhoneTokenAsync(user.Id, cancellationToken);
        return otp is not null && otp.TryConsume(
            OtpTokenType.PASSWORD_RESET, phoneNumber, HashCode(user, phoneNumber, code), now);
    }

    private string HashCode(User user, string phoneNumber, string code)
    {
        var data = $"password-reset-otp:{user.Id:N}:{phoneNumber}:{user.SecurityStamp}:{code}";
        return OtpCode.Hash(data, jwtOptions.SigningKey);
    }
}
