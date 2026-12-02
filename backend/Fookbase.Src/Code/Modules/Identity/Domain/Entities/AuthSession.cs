using Volo.Abp.Domain.Entities;
using System.ComponentModel.DataAnnotations;
using Fookbase.Api.Modules.Identity.Common;
using Microsoft.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Identity.Entities;

[Index(nameof(UserId), nameof(ExpiresAtUtc))]
public sealed class AuthSession : Entity
{
    public Guid Id { get; private set; }

    public Guid UserId { get; private set; }

    public User User { get; private set; } = null!;

    [MaxLength(256)]
    public string? UserAgent { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset LastSeenAtUtc { get; private set; }

    public DateTimeOffset ExpiresAtUtc { get; private set; }

    public DateTimeOffset? RevokedAtUtc { get; private set; }

    private AuthSession() { }

    public AuthSession(Guid userId, string? userAgent, DateTimeOffset now, DateTimeOffset expiresAt)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        UserAgent = IdentityInputSanitizer.SanitizeUserAgent(userAgent);
        CreatedAtUtc = now;
        LastSeenAtUtc = now;
        ExpiresAtUtc = expiresAt;
    }

    public override object[] GetKeys() => [Id];

    public bool IsActiveAt(DateTimeOffset now) => RevokedAtUtc is null && ExpiresAtUtc > now;

    public void Touch(DateTimeOffset now) => LastSeenAtUtc = now;

    public void Revoke(DateTimeOffset now) => RevokedAtUtc ??= now;

}
