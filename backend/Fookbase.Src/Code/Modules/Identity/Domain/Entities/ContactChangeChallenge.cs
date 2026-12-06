using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Domain.Enums;

namespace Fookbase.Api.Modules.Identity.Entities;

internal sealed class ContactChangeChallenge
{
    [Key]
    public Guid UserId { get; private set; }

    public User User { get; private set; } = null!;

    public Guid ChallengeId { get; private set; }

    public ContactKind TargetKind { get; private set; }

    [MaxLength(256)]
    public string TargetValue { get; private set; } = string.Empty;

    [MaxLength(256)]
    public string? AccountSecurityStamp { get; private set; }

    [MaxLength(32)]
    public byte[] CodeHash { get; private set; } = [];

    public bool CurrentContactVerified { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset NextStartAllowedAtUtc { get; private set; }

    public DateTimeOffset StartLimitWindowAtUtc { get; private set; }

    public int StartCount { get; private set; }

    public int FailedAttemptCount { get; private set; }

    private ContactChangeChallenge() { }

    public ContactChangeChallenge(Guid userId) => UserId = userId;

    public bool TryStart(Guid challengeId, ContactIdentifier target, string? securityStamp, byte[] codeHash, bool readyToConfirm, DateTimeOffset now)
    {
        if (NextStartAllowedAtUtc > now) return false;

        (StartLimitWindowAtUtc, StartCount) = IdentityChallengeWindow.ResetIfExpired(StartLimitWindowAtUtc, StartCount, now);
        if (StartCount >= IdentityModuleConstants.Challenges.MaximumSendsPerWindow) return false;

        ChallengeId = challengeId;
        TargetKind = target.Kind;
        TargetValue = target.Value;
        AccountSecurityStamp = securityStamp;
        CurrentContactVerified = readyToConfirm;
        NextStartAllowedAtUtc = now.AddMinutes(1);
        StartCount++;
        SetCode(codeHash, now);
        return true;
    }

    public bool IsUsable(Guid challengeId, string? securityStamp, bool currentContactVerified, DateTimeOffset now) =>
        ChallengeId == challengeId && AccountSecurityStamp == securityStamp &&
        CurrentContactVerified == currentContactVerified && ExpiresAtUtc > now &&
        FailedAttemptCount < IdentityModuleConstants.Challenges.MaximumFailedAttempts;

    public void RejectCode() => FailedAttemptCount++;

    public void VerifyCurrentContact(byte[] codeHash, DateTimeOffset now)
    {
        CurrentContactVerified = true;
        SetCode(codeHash, now);
    }

    public void Complete(DateTimeOffset now)
    {
        ExpiresAtUtc = now;
        TargetValue = string.Empty;
        AccountSecurityStamp = null;
        CodeHash = [];
    }

    private void SetCode(byte[] codeHash, DateTimeOffset now)
    {
        CodeHash = codeHash;
        ExpiresAtUtc = now.AddMinutes(10);
        FailedAttemptCount = 0;
    }
}
