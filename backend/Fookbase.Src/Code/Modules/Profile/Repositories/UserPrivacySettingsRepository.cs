using Fookbase.Api.Modules.Profile.Domain.Enums;
using Fookbase.Api.Modules.Profile.Entities;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Domain.Repositories.EntityFrameworkCore;

namespace Fookbase.Api.Modules.Profile.Repositories;

public sealed class UserPrivacySettingsRepository(FookbaseDbContextProvider dbContextProvider)
    : EfCoreRepository<FookbaseDbContext, UserPrivacySettings>(dbContextProvider)
{
    private readonly FookbaseDbContext dbContext = dbContextProvider.Context;

    internal Task<FriendRequestPolicy?> FindFriendRequestPolicyAsync(
        Guid userId,
        CancellationToken cancellationToken) =>
        dbContext.UserPrivacySettings.AsNoTracking()
            .Where(settings => settings.UserId == userId)
            .Select(settings => (FriendRequestPolicy?)settings.FriendRequestPolicy)
            .SingleOrDefaultAsync(cancellationToken);

    internal Task<RelationshipListVisibility?> FindRelationshipListVisibilityAsync(
        Guid userId,
        bool isFollowList,
        CancellationToken cancellationToken) =>
        dbContext.UserPrivacySettings.AsNoTracking()
            .Where(settings => settings.UserId == userId)
            .Select(settings => (RelationshipListVisibility?)(isFollowList
                ? settings.FollowListVisibility
                : settings.FriendListVisibility))
            .SingleOrDefaultAsync(cancellationToken);
}
