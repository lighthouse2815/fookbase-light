using Fookbase.Api.Modules.Users.Common;
using Fookbase.Api.Shared.Caching;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;

namespace Fookbase.Api.Modules.Users.Repositories;

internal sealed class AuthorDisplayCache(
    [FromKeyedServices(CacheVersions.ReadCacheServiceKey)] HybridCache cache,
    CacheVersions versions)
{
    private static readonly HybridCacheEntryOptions ReadOptions = new()
    {
        LocalCacheExpiration = TimeSpan.FromSeconds(20),
        Flags = HybridCacheEntryFlags.DisableUnderlyingData
    };

    private static readonly HybridCacheEntryOptions WriteOptions = new()
    {
        Expiration = TimeSpan.FromMinutes(1),
        LocalCacheExpiration = TimeSpan.FromSeconds(20)
    };

    internal async Task<Dictionary<Guid, AuthorDisplayIdentity>> LoadAsync(
        FookbaseDbContext dbContext, Guid[] userIds, CancellationToken cancellationToken)
    {
        var version = versions.Get(CacheRegion.AuthorDisplay);
        var cached = await Task.WhenAll(userIds.Select(userId => cache.GetOrCreateAsync<AuthorDisplayIdentity?>(
            Key(userId), static _ => ValueTask.FromResult<AuthorDisplayIdentity?>(null),
            ReadOptions, cancellationToken: cancellationToken).AsTask()));

        var authors = new Dictionary<Guid, AuthorDisplayIdentity>(userIds.Length);
        var missing = new List<Guid>();
        for (var index = 0; index < userIds.Length; index++)
        {
            var userId = userIds[index];
            if (cached[index] is { } author)
            {
                authors.Add(userId, author);
            }
            else
            {
                missing.Add(userId);
            }
        }

        if (missing.Count > 0)
        {
            var loaded = await QueryAsync(dbContext, missing.ToArray(), cancellationToken);
            foreach (var (userId, author) in loaded)
            {
                authors.Add(userId, author);
            }

            await Task.WhenAll(loaded.Values.Select(author => cache.SetAsync(
                Key(author.UserId), author, WriteOptions, cancellationToken: cancellationToken).AsTask()));
        }

        return authors;

        string Key(Guid userId) => $"author-display:{version}:{userId:N}";
    }

    internal static Task<Dictionary<Guid, AuthorDisplayIdentity>> QueryAsync(
        FookbaseDbContext dbContext, Guid[] userIds, CancellationToken cancellationToken) =>
        dbContext.Users.AsNoTracking().Where(user => userIds.Contains(user.Id))
            .Select(user => new
            {
                user.Id,
                user.UserName,
                HasProfile = user.Profile != null,
                DisplayName = user.Profile == null ? null : user.Profile.DisplayName,
                AvatarMediaId = user.Profile == null ? null : user.Profile.AvatarMediaId
            })
            .ToDictionaryAsync(row => row.Id, row => new AuthorDisplayIdentity(
                row.Id, row.UserName is null ? null : PublicProfileHandle.From(row.UserName),
                row.HasProfile, row.DisplayName, row.AvatarMediaId), cancellationToken);
}

internal sealed record AuthorDisplayIdentity(Guid UserId, string? Username, bool HasProfile, string? DisplayName, Guid? AvatarMediaId);
