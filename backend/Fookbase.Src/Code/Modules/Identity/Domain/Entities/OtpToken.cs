using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Fookbase.Api.Modules.Identity.Domain.Enums;
using Fookbase.Api.Persistence.Annotations;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Entities;

namespace Fookbase.Api.Modules.Identity.Entities;

[Index(nameof(Contact), IsUnique = true)]
[IndexFilter("\"UserId\" IS NULL AND \"Type\" = 0", nameof(Contact))]
[Index(nameof(UserId), IsUnique = true, Name = EmailIndexName)]
[IndexFilter("\"UserId\" IS NOT NULL AND \"Contact\" LIKE '%@%'", nameof(UserId), IndexName = EmailIndexName)]
[Index(nameof(UserId), IsUnique = true, Name = PhoneIndexName)]
[IndexFilter("\"UserId\" IS NOT NULL AND \"Contact\" NOT LIKE '%@%'", nameof(UserId), IndexName = PhoneIndexName)]
public sealed class OtpToken : Entity
{
    private const string EmailIndexName = "IX_OtpTokens_UserId_Email";
    private const string PhoneIndexName = "IX_OtpTokens_UserId_Phone";

    public Guid Id { get; private set; }

    public OtpTokenType Type { get; private set; }

    public Guid? UserId { get; private set; }

    [DeleteBehavior(DeleteBehavior.Cascade)]
    public User? User { get; private set; }

    [MaxLength(256)]
    public string Contact { get; private set; } = string.Empty;

    [MaxLength(64)]
    public string CodeHash { get; private set; } = string.Empty;

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? ConsumedAtUtc { get; private set; }

    public int FailedAttemptCount { get; private set; }

    public int SendCount { get; private set; }

    public DateTimeOffset SendWindowStartedAtUtc { get; private set; }

    public DateTimeOffset NextSendAllowedAtUtc { get; private set; }

    private OtpToken() { }

    internal OtpToken(Guid? userId, DateTimeOffset now)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        SendWindowStartedAtUtc = now;
        NextSendAllowedAtUtc = now;
    }

    public override object[] GetKeys() => [Id];

    internal bool TryResend(string codeHash, DateTimeOffset now) =>
        ConsumedAtUtc is null && ExpiresAtUtc > now && TryIssue(Type, Contact, codeHash, now);

    internal bool TryIssue(OtpTokenType type, string contact, string codeHash, DateTimeOffset now)
    {
        // The confirmation can replace the consumed code immediately on the same channel.
        var continuesReplacement = Type == OtpTokenType.CONTACT_REPLACE_VERIFY_CURRENT &&
            type == OtpTokenType.CONTACT_REPLACE_CONFIRM && ConsumedAtUtc is not null;
        if (!continuesReplacement && NextSendAllowedAtUtc > now) return false;

        var (windowStart, sendCount) = IdentityChallengeWindow.ResetIfExpired(SendWindowStartedAtUtc, SendCount, now);
        if (!continuesReplacement && sendCount >= IdentityModuleConstants.Challenges.MaximumSendsPerWindow) return false;

        IdentityInputValidator.ValidateText(contact, 256, nameof(contact));
        IdentityInputValidator.ValidateSha256Hex(codeHash, "Mã băm OTP", nameof(codeHash));
        Type = type;
        Contact = contact;
        CodeHash = codeHash;
        ExpiresAtUtc = now.AddMinutes(10);
        ConsumedAtUtc = null;
        FailedAttemptCount = 0;
        SendWindowStartedAtUtc = windowStart;
        SendCount = continuesReplacement ? sendCount : sendCount + 1;
        NextSendAllowedAtUtc = now.AddMinutes(1);
        return true;
    }

    internal bool TryConsume(OtpTokenType type, string contact, string codeHash, DateTimeOffset now)
    {
        if (Type != type || Contact != contact || ConsumedAtUtc is not null || ExpiresAtUtc <= now ||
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
