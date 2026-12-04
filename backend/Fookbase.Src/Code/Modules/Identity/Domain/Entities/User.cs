using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.Profile.Entities;
using Microsoft.AspNetCore.Identity;

namespace Fookbase.Api.Modules.Identity.Entities;

public sealed class User : IdentityUser<Guid>
{
    public DateTimeOffset CreatedAt { get; private set; }

    public bool IsActive { get; private set; }

    public UserProfile? Profile { get; private set; }

    public UserPrivacySettings? PrivacySettings { get; private set; }

    public UserModerationState? ModerationState { get; private set; }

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
}
