using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Identity.Entities;

public sealed class ContactChangeChallenge : Entity
{
    [Key]
    public Guid UserId { get; private set; }

    public User User { get; private set; } = null!;

    public ContactKind TargetKind { get; private set; }

    [MaxLength(256)]
    public string TargetValue { get; private set; } = string.Empty;

    [MaxLength(256)]
    public string? AccountSecurityStamp { get; private set; }

    [MaxLength(256)]
    public string Recipient { get; private set; } = string.Empty;

    [MaxLength(64)]
    public string CodeHash { get; private set; } = string.Empty;

    public int FailedAttemptCount { get; private set; }

    public bool CurrentContactVerified { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset NextStartAllowedAtUtc { get; private set; }

    public DateTimeOffset StartLimitWindowAtUtc { get; private set; }

    public int StartCount { get; private set; }

    private ContactChangeChallenge() { }

    public ContactChangeChallenge(Guid userId) => UserId = userId;

    public override object[] GetKeys() => [UserId];

    public bool TryStart(ContactIdentifier target, string? securityStamp, bool readyToConfirm, DateTimeOffset now)
    {
        if (NextStartAllowedAtUtc > now) return false;

        (StartLimitWindowAtUtc, StartCount) = IdentityChallengeWindow.ResetIfExpired(StartLimitWindowAtUtc, StartCount, now);
        if (StartCount >= IdentityModuleConstants.Challenges.MaximumSendsPerWindow) return false;

        TargetKind = target.Kind;
        TargetValue = target.Value;
        AccountSecurityStamp = securityStamp;
        CurrentContactVerified = readyToConfirm;
        NextStartAllowedAtUtc = now.AddMinutes(1);
        StartCount++;
        ExpiresAtUtc = now.AddMinutes(10);
        return true;
    }

    public bool IsUsable(string? securityStamp, bool currentContactVerified, DateTimeOffset now) =>
        AccountSecurityStamp == securityStamp &&
        CurrentContactVerified == currentContactVerified && ExpiresAtUtc > now;

    internal void SetCode(string recipient, string codeHash)
    {
        IdentityInputValidator.ValidateText(recipient, 256, nameof(recipient));
        IdentityInputValidator.ValidateSha256Hex(codeHash, "Mã băm OTP", nameof(codeHash));
        Recipient = recipient;
        CodeHash = codeHash;
        FailedAttemptCount = 0;
    }

    internal bool TryConsumeCode(string recipient, string? codeHash, DateTimeOffset now)
    {
        if (Recipient != recipient || CodeHash.Length == 0 || ExpiresAtUtc <= now ||
            FailedAttemptCount >= IdentityModuleConstants.Challenges.MaximumFailedAttempts)
        {
            return false;
        }

        if (codeHash is null || !OtpCode.MatchesHash(CodeHash, codeHash))
        {
            FailedAttemptCount++;
            return false;
        }

        CodeHash = string.Empty;
        return true;
    }

    public void VerifyCurrentContact(DateTimeOffset now)
    {
        CurrentContactVerified = true;
        ExpiresAtUtc = now.AddMinutes(10);
    }

    public void Complete(DateTimeOffset now)
    {
        ExpiresAtUtc = now;
        TargetValue = string.Empty;
        AccountSecurityStamp = null;
        Recipient = string.Empty;
        CodeHash = string.Empty;
    }
}
