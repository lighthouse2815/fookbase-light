using System.Collections.Concurrent;

namespace Fookbase.Api.Shared.Caching;

[Flags]
internal enum CacheRegion
{
    None = 0,
    TopHashtags = 1 << 0,
    AdminDashboard = 1 << 1,
    Groups = 1 << 2,
    Pages = 1 << 3,
    Profiles = 1 << 4,
    Posts = 1 << 5,
    AdSettings = 1 << 6,
    PostStatistics = 1 << 7,
    AuthorDisplay = 1 << 8
}

internal sealed class CacheVersions
{
    internal const string ReadCacheServiceKey = "FookbaseReadData";

    private static readonly CacheRegion[] Regions = Enum.GetValues<CacheRegion>();
    private readonly ConcurrentDictionary<CacheRegion, string> versions = new();

    internal string Get(CacheRegion region) =>
        versions.GetOrAdd(region, static _ => Guid.NewGuid().ToString("N"));

    internal void Invalidate(CacheRegion affected)
    {
        // In-flight requests can finish writing entries under their previous version.
        var version = Guid.NewGuid().ToString("N");
        foreach (var region in Regions)
        {
            if ((affected & region) != CacheRegion.None)
            {
                versions[region] = version;
            }
        }
    }
}
