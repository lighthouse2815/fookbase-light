using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Config;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Shared.ErrorHandling;
using Microsoft.AspNetCore.Identity;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class ContactChangeOtpService(
    OtpTokenRepository otpTokenRepository,
    UserManager<User> userManager,
    JwtOptions jwtOptions)
{
    internal async Task<(OtpToken Token, string Code)> IssueAsync(
        User user,
        OtpTokenType type,
        ContactKind targetKind,
        ContactIdentifier recipient,
        string? grant,
        CancellationToken cancellationToken)
    {
        var tokens = await otpTokenRepository.ListAccountTokensAsync(user.Id, cancellationToken);
        var now = DateTimeOffset.UtcNow;

        if (type != OtpTokenType.CONTACT_REPLACE_CONFIRM &&
            (tokens.Any(token => token.NextSendAllowedAtUtc > now) || tokens.Sum(token =>
                IdentityChallengeWindow.ResetIfExpired(token.SendWindowStartedAtUtc, token.SendCount, now).SendCount)
                >= IdentityModuleConstants.Challenges.MaximumSendsPerWindow))
        {
            throw new BusinessException(ErrorCode.RATE_LIMIT_EXCEEDED);
        }

        var existingToken = tokens.SingleOrDefault(token => ContactIdentifier.Parse(token.Contact).Kind == recipient.Kind);
        var otp = existingToken ?? new OtpToken(user.Id, now);
        var code = OtpCode.Create();
        var codeHash = HashCode(user, otp.Id, type, targetKind, recipient, grant, code);

        if (!otp.TryIssue(type, recipient.Value, codeHash, now))
        {
            throw new BusinessException(ErrorCode.RATE_LIMIT_EXCEEDED);
        }

        if (existingToken is null)
        {
            await otpTokenRepository.InsertAsync(otp, cancellationToken: cancellationToken);
        }

        return (otp, code);
    }

    internal async Task<OtpToken> GetAccountTokenAsync(Guid userId, Guid otpId, CancellationToken cancellationToken) =>
        await otpTokenRepository.FindAccountTokenAsync(userId, otpId, cancellationToken)
        ?? throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);

    internal bool TryConsume(
        User user,
        OtpToken otp,
        OtpTokenType type,
        ContactKind targetKind,
        ContactIdentifier recipient,
        string code,
        string? grant = null) =>
        OtpCode.IsValid(code) && otp.TryConsume(type, recipient.Value,
            HashCode(user, otp.Id, type, targetKind, recipient, grant, code), DateTimeOffset.UtcNow);

    internal Task<string> GenerateGrantAsync(User user, ContactKind targetKind) =>
        userManager.GenerateUserTokenAsync(user, ContactChangeTokenProvider.ProviderName, GrantPurpose(targetKind));

    internal async Task EnsureGrantAsync(User user, ContactKind targetKind, string? grant)
    {
        if (string.IsNullOrWhiteSpace(grant) || !await userManager.VerifyUserTokenAsync(
                user, ContactChangeTokenProvider.ProviderName, GrantPurpose(targetKind), grant))
        {
            throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);
        }
    }

    private static string GrantPurpose(ContactKind targetKind) => $"ReplaceContact:{targetKind}";

    private string HashCode(
        User user, Guid otpId, OtpTokenType type, ContactKind targetKind, ContactIdentifier recipient, string? grant, string code) =>
        OtpCode.Hash($"contact-change:{user.Id:N}:{otpId:N}:{user.SecurityStamp}:{type}:{targetKind}:{recipient.Value}:{grant}:{code}",
            jwtOptions.SigningKey);
}
