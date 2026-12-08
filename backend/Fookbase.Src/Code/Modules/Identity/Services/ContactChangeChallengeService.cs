using System.Security.Cryptography;
using System.Text;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Config;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Identity.Repositories;
using Fookbase.Api.Shared.ErrorHandling;

namespace Fookbase.Api.Modules.Identity.Services;

public sealed class ContactChangeChallengeService(
    ContactChangeChallengeRepository contactChangeChallengeRepository,
    JwtOptions jwtOptions)
{
    internal async Task<(ContactChangeChallenge Challenge, string Code)> StartAsync(
        User user,
        ContactIdentifier target,
        ContactIdentifier recipient,
        bool readyToConfirm,
        CancellationToken cancellationToken)
    {
        var challenge = await contactChangeChallengeRepository.FindByUserIdAsync(user.Id, cancellationToken);

        if (challenge is null)
        {
            challenge = new ContactChangeChallenge(user.Id);
            await contactChangeChallengeRepository.InsertAsync(challenge, cancellationToken: cancellationToken);
        }

        var now = DateTimeOffset.UtcNow;

        if (!challenge.TryStart(target, user.SecurityStamp, readyToConfirm, now))
        {
            throw new BusinessException(ErrorCode.RATE_LIMIT_EXCEEDED);
        }

        var code = OtpCode.Create();
        challenge.SetCode(recipient.Value, HashCode(challenge, recipient, code));
        return (challenge, code);
    }

    internal async Task<ContactChangeChallenge> GetChallengeAsync(
        User user,
        bool currentContactVerified,
        CancellationToken cancellationToken)
    {
        var challenge = await contactChangeChallengeRepository.FindByUserIdAsync(user.Id, cancellationToken);

        return challenge is not null &&
            challenge.IsUsable(user.SecurityStamp, currentContactVerified, DateTimeOffset.UtcNow)
            ? challenge
            : throw new BusinessException(ErrorCode.INVALID_CONTACT_CHANGE_CODE);
    }

    internal bool TryConsumeCode(
        ContactChangeChallenge challenge,
        ContactIdentifier recipient,
        string code)
    {
        var codeHash = OtpCode.IsValid(code)
            ? HashCode(challenge, recipient, code)
            : null;
        return challenge.TryConsumeCode(recipient.Value, codeHash, DateTimeOffset.UtcNow);
    }

    internal string IssueTargetCode(
        ContactChangeChallenge challenge,
        ContactIdentifier target,
        string verifiedCode)
    {
        string targetCode;
        do
        {
            targetCode = OtpCode.Create();
        } while (targetCode == verifiedCode);

        challenge.VerifyCurrentContact(DateTimeOffset.UtcNow);
        challenge.SetCode(target.Value, HashCode(challenge, target, targetCode));
        return targetCode;
    }

    private string HashCode(ContactChangeChallenge challenge, ContactIdentifier recipient, string code)
    {
        // Milliseconds survive PostgreSQL's timestamp precision when the request is reloaded.
        var expiration = challenge.ExpiresAtUtc.ToUnixTimeMilliseconds();
        var data = FormattableString.Invariant(
            $"contact-change:{challenge.UserId:N}:{expiration}:{challenge.CurrentContactVerified}:{recipient.Kind}:{recipient.Value}:{code}");
        return Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(jwtOptions.SigningKey), Encoding.UTF8.GetBytes(data)));
    }
}
