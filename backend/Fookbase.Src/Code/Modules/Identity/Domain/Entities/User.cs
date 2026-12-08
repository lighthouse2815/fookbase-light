using System.ComponentModel;
using Fookbase.Api.Modules.Profile.Entities;
using Microsoft.AspNetCore.Identity;

namespace Fookbase.Api.Modules.Identity.Entities;

public sealed class User : IdentityUser<Guid>
{
    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsActive { get; private set; }

    [DefaultValue(0)]
    public int WarningCount { get; private set; }

    public DateTimeOffset? SuspendedUntilUtc { get; private set; }

    public DateTimeOffset? ModerationDisabledAtUtc { get; private set; }

    public DateTimeOffset? ModerationUpdatedAtUtc { get; private set; }

    public UserProfile? Profile { get; private set; }

    public UserPrivacySettings? PrivacySettings { get; private set; }

    private User(){}

    public User(Guid id, string? email, string userName, DateTimeOffset createdAt)
    {
        Id = id;
        Email = email;
        UserName = userName;
        CreatedAt = createdAt;
        IsActive = true;
    }

    public void Disable() => IsActive = false;

    public void Enable() => IsActive = true;

    internal bool IsRestrictedByModerationAt(DateTimeOffset now) =>
        ModerationDisabledAtUtc.HasValue || SuspendedUntilUtc > now;

    internal void Warn(DateTimeOffset now)
    {
        WarningCount++;
        UpdateModeration(now);
    }

    internal void Suspend(DateTimeOffset until, DateTimeOffset now)
    {
        SuspendedUntilUtc = until;
        UpdateModeration(now);
    }

    internal void Unsuspend(DateTimeOffset now)
    {
        SuspendedUntilUtc = null;
        UpdateModeration(now);
    }

    internal void DisableByModeration(DateTimeOffset now)
    {
        ModerationDisabledAtUtc ??= now;
        UpdateModeration(now);
    }

    internal void ClearModerationDisable(DateTimeOffset now)
    {
        ModerationDisabledAtUtc = null;
        UpdateModeration(now);
    }

    private void UpdateModeration(DateTimeOffset now)
    {
        ModerationUpdatedAtUtc = now;
        // Identity uses the concurrency stamp when updating the full user row.
        ConcurrencyStamp = Guid.NewGuid().ToString();
    }
}
