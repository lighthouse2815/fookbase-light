using System.Data.Common;
using Fookbase.Api.Modules.Admin.Entities;
using Fookbase.Api.Modules.Ads.Entities;
using Fookbase.Api.Modules.Friends.Entities;
using Fookbase.Api.Modules.Groups.Entities;
using Fookbase.Api.Modules.Identity.Entities;
using Fookbase.Api.Modules.Media.Entities;
using Fookbase.Api.Modules.Pages.Entities;
using Fookbase.Api.Modules.Posts.Entities;
using Fookbase.Api.Modules.Reels.Entities;
using Fookbase.Api.Modules.Profile.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Fookbase.Api.Shared.Caching;

internal sealed class CacheInvalidationInterceptor(CacheVersions versions)
    : DbTransactionInterceptor, ISaveChangesInterceptor, IDbCommandInterceptor
{
    private const string TagPrefix = "Fookbase.Cache.Invalidate:";
    private CacheRegion currentSave;
    private Guid? pendingTransactionId;
    private CacheRegion pendingChanges;

    internal static string Tag(CacheRegion region) => TagPrefix + region;

    public InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        currentSave = CacheRegion.None;
        foreach (var entry in eventData.Context!.ChangeTracker.Entries())
        {
            if (entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            {
                currentSave |= GetAffectedRegions(entry);
            }
        }

        return result;
    }

    public ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
        new(SavingChanges(eventData, result));

    public int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (currentSave != CacheRegion.None && result > 0)
        {
            RecordChanges(eventData.Context!, currentSave);
        }

        return result;
    }

    public ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) =>
        new(SavedChanges(eventData, result));

    public int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        if (result > 0 && eventData.CommandSource is CommandSource.ExecuteDelete or CommandSource.ExecuteUpdate)
        {
            // Bulk writes bypass the change tracker. Their EF query tag identifies the affected cache.
            var sql = command.CommandText.AsSpan();
            const string commentPrefix = "-- " + TagPrefix;
            if (sql.StartsWith(commentPrefix, StringComparison.Ordinal))
            {
                var tagValue = sql[commentPrefix.Length..];
                var endOfLine = tagValue.IndexOf('\n');
                if (endOfLine >= 0 && Enum.TryParse<CacheRegion>(tagValue[..endOfLine].TrimEnd(), out var region))
                {
                    RecordChanges(eventData.Context!, region);
                }
            }
        }

        return result;
    }

    public ValueTask<int> NonQueryExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default) =>
        new(NonQueryExecuted(command, eventData, result));

    public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
    {
        if (pendingTransactionId == eventData.TransactionId)
        {
            versions.Invalidate(pendingChanges);
            pendingTransactionId = null;
            pendingChanges = CacheRegion.None;
        }
    }

    public override Task TransactionCommittedAsync(
        DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        TransactionCommitted(transaction, eventData);
        return Task.CompletedTask;
    }

    private void RecordChanges(DbContext context, CacheRegion regions)
    {
        if (context.Database.CurrentTransaction is { } transaction)
        {
            pendingChanges = pendingTransactionId == transaction.TransactionId
                ? pendingChanges | regions
                : regions;
            pendingTransactionId = transaction.TransactionId;
        }
        else
        {
            versions.Invalidate(regions);
        }
    }

    private static CacheRegion GetAffectedRegions(EntityEntry entry) => entry.Entity switch
    {
        Post => PostRegions(entry),
        Group => CacheRegion.Groups | CommunityVisibilityRegions(entry,
            nameof(Group.Privacy), nameof(Group.DeletedAtUtc), nameof(Group.ModerationRestrictedAtUtc)),
        Page => CacheRegion.Pages | CacheRegion.Posts | CommunityVisibilityRegions(entry,
            nameof(Page.Status), nameof(Page.DeletedAtUtc), nameof(Page.ModerationRestrictedAtUtc)),
        GroupMember or GroupRule => CacheRegion.Groups,
        PageFollower => CacheRegion.Pages,
        PostHashtag or Hashtag => CacheRegion.TopHashtags | CacheRegion.Posts,
        PostStats or PostReaction or PostShare or Comment or ReelView =>
            CacheRegion.Posts | CacheRegion.PostStatistics,
        PostMedia or PostMention or MediaAsset => CacheRegion.Posts,
        User => UserRegions(entry),
        UserProfile => CacheRegion.Profiles | CacheRegion.Posts |
            AuthorDisplayRegion(entry, nameof(UserProfile.DisplayName), nameof(UserProfile.AvatarMediaId)),
        UserPrivacySettings or UserFollow or BlockedUser => CacheRegion.Profiles,
        ContentReport => CacheRegion.AdminDashboard,
        AdBanner => CacheRegion.AdSettings,
        _ => CacheRegion.None
    };

    private static CacheRegion PostRegions(EntityEntry entry)
    {
        var regions = CacheRegion.Posts;
        if (entry.State == EntityState.Deleted || HasModifiedProperty(entry,
            nameof(Post.CreatedAtUtc), nameof(Post.ContainerType), nameof(Post.ContainerId),
            nameof(Post.PostType), nameof(Post.Privacy), nameof(Post.DeletedAtUtc)))
        {
            regions |= CacheRegion.TopHashtags;
        }

        if (entry.State != EntityState.Modified ||
            HasModifiedProperty(entry, nameof(Post.CreatedAtUtc), nameof(Post.DeletedAtUtc)))
        {
            regions |= CacheRegion.AdminDashboard;
        }

        if (entry.State is EntityState.Added or EntityState.Deleted)
        {
            regions |= CacheRegion.PostStatistics;
        }

        return regions;
    }

    private static CacheRegion CommunityVisibilityRegions(EntityEntry entry, params string[] names) =>
        entry.State != EntityState.Modified || HasModifiedProperty(entry, names)
            ? CacheRegion.TopHashtags | CacheRegion.Posts
            : CacheRegion.None;

    private static CacheRegion UserRegions(EntityEntry entry)
    {
        if (entry.State == EntityState.Deleted)
        {
            return CacheRegion.Profiles | CacheRegion.Posts | CacheRegion.AdminDashboard |
                CacheRegion.Groups | CacheRegion.Pages | CacheRegion.TopHashtags |
                CacheRegion.AdSettings | CacheRegion.PostStatistics | CacheRegion.AuthorDisplay;
        }

        var regions = AuthorDisplayRegion(entry, nameof(User.UserName));
        if (entry.State == EntityState.Added || HasModifiedProperty(entry, nameof(User.IsActive), nameof(User.CreatedAt)))
        {
            regions |= CacheRegion.AdminDashboard;
        }

        if (HasModifiedProperty(entry, nameof(User.UserName), nameof(User.IsActive)))
        {
            regions |= CacheRegion.Profiles | CacheRegion.Posts;
        }

        return regions;
    }

    private static CacheRegion AuthorDisplayRegion(EntityEntry entry, params string[] names) =>
        entry.State != EntityState.Modified || HasModifiedProperty(entry, names)
            ? CacheRegion.AuthorDisplay
            : CacheRegion.None;

    private static bool HasModifiedProperty(EntityEntry entry, params string[] names) =>
        entry.State == EntityState.Modified && names.Any(name => entry.Property(name).IsModified);
}
