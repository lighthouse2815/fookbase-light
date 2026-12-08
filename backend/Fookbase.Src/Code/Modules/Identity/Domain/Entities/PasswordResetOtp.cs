using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Identity.Entities;

[Index(nameof(UserId), IsUnique = true)]
public sealed class PasswordResetOtp : Entity
{
    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public User User { get; private set; } = null!;

    [MaxLength(32)]
    public string PhoneNumber { get; private set; } = string.Empty;

    [MaxLength(64)]
    public string CodeHash { get; private set; } = string.Empty;

    public DateTimeOffset IssuedAtUtc { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? ConsumedAtUtc { get; private set; }

    public int FailedAttemptCount { get; private set; }

    public int SendCount { get; private set; }

    public DateTimeOffset SendLimitWindowStartedAtUtc { get; private set; }

    private PasswordResetOtp() { }

    internal PasswordResetOtp(Guid userId, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        SendLimitWindowStartedAtUtc = now;
    }

    public override object[] GetKeys() => [Id];

    internal bool TryIssue(string phoneNumber, string codeHash, DateTimeOffset now)
    {
        if (SendCount > 0 && IssuedAtUtc.AddMinutes(1) > now) return false;

        var (windowStart, sendCount) = IdentityChallengeWindow.ResetIfExpired(SendLimitWindowStartedAtUtc, SendCount, now);
        if (sendCount >= IdentityModuleConstants.Challenges.MaximumSendsPerWindow) return false;

        IdentityInputValidator.ValidateText(phoneNumber, 32, nameof(phoneNumber));
        IdentityInputValidator.ValidateSha256Hex(codeHash, "Mã băm OTP", nameof(codeHash));
        PhoneNumber = phoneNumber;
        CodeHash = codeHash;
        IssuedAtUtc = now;
        ExpiresAtUtc = now.AddMinutes(10);
        ConsumedAtUtc = null;
        FailedAttemptCount = 0;
        SendLimitWindowStartedAtUtc = windowStart;
        SendCount = sendCount + 1;
        return true;
    }

    internal bool TryConsume(string phoneNumber, string codeHash, DateTimeOffset now)
    {
        if (PhoneNumber != phoneNumber || ConsumedAtUtc is not null || ExpiresAtUtc <= now ||
            FailedAttemptCount >= IdentityModuleConstants.Challenges.MaximumFailedAttempts)
        {
            return false;
        }

        if (!OtpCode.MatchesHash(CodeHash, codeHash))
        {
            FailedAttemptCount++;
            return false;
        }

        ConsumedAtUtc = now;
        return true;
    }
}
