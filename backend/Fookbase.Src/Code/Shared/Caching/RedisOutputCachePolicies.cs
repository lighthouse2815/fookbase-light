using Fookbase.Api.Modules.Identity.Common;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Net.Http.Headers;

namespace Fookbase.Api.Shared.Caching;

internal static class RedisOutputCachePolicies
{
    internal const string AdminTopHashtags = nameof(AdminTopHashtags);
    internal const string AdminDashboard = nameof(AdminDashboard);
    internal const string AdminAdSettings = nameof(AdminAdSettings);
    internal const string PublicGroups = nameof(PublicGroups);
    internal const string GroupDiscovery = nameof(GroupDiscovery);
    internal const string PublicPages = nameof(PublicPages);
    internal const string PublicProfiles = nameof(PublicProfiles);
    internal const string CurrentProfile = nameof(CurrentProfile);
    internal const string PublicPosts = nameof(PublicPosts);

    internal static void Configure(OutputCacheOptions options, CacheVersions versions)
    {
        options.MaximumBodySize = 512 * 1024;
        options.UseCaseSensitivePaths = true;
        options.AddPolicy(AdminTopHashtags, new ReadPolicy(versions, CacheRegion.TopHashtags, Audience.Admin));
        options.AddPolicy(AdminDashboard, new ReadPolicy(versions, CacheRegion.AdminDashboard, Audience.Admin));
        options.AddPolicy(AdminAdSettings, new ReadPolicy(versions, CacheRegion.AdSettings, Audience.Admin));
        options.AddPolicy(PublicGroups, new ReadPolicy(versions, CacheRegion.Groups, Audience.Guest));
        options.AddPolicy(GroupDiscovery, new ReadPolicy(versions, CacheRegion.Groups, Audience.Shared));
        options.AddPolicy(PublicPages, new ReadPolicy(versions, CacheRegion.Pages, Audience.Guest));
        options.AddPolicy(PublicProfiles, new ReadPolicy(versions, CacheRegion.Profiles, Audience.Guest));
        options.AddPolicy(CurrentProfile, new ReadPolicy(versions, CacheRegion.Profiles, Audience.PerUser));
        options.AddPolicy(PublicPosts, new ReadPolicy(versions, CacheRegion.Posts, Audience.Guest));
    }

    private enum Audience
    {
        Guest,
        Shared,
        PerUser,
        Admin
    }

    private sealed class ReadPolicy(CacheVersions versions, CacheRegion region, Audience audience)
        : IOutputCachePolicy
    {
        private static readonly string[] VaryByHeaders = [HeaderNames.Accept, HeaderNames.AcceptCharset, HeaderNames.Origin];

        public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellationToken)
        {
            var http = context.HttpContext;
            var request = http.Request;
            if (!HttpMethods.IsGet(request.Method) || !IsEligibleViewer(http) ||
                request.Path.Value?.Length > 256 || request.QueryString.Value?.Length > 512)
            {
                return ValueTask.CompletedTask;
            }

            // Model binding can use the first value, while output cache sorts repeated query values.
            if (request.Query.Any(pair => pair.Value.Count != 1))
            {
                return ValueTask.CompletedTask;
            }

            if (audience == Audience.PerUser)
            {
                if (http.User.GetUserIdOrNull() is not { } userId)
                {
                    return ValueTask.CompletedTask;
                }

                context.CacheVaryByRules.VaryByValues["userId"] = userId.ToString("N");
            }
            else if (region == CacheRegion.TopHashtags)
            {
                var days = "7";
                if (request.Query.TryGetValue("days", out var values))
                {
                    if (values[0] is not ("7" or "30"))
                    {
                        return ValueTask.CompletedTask;
                    }

                    days = values[0]!;
                }

                context.CacheVaryByRules.VaryByValues["days"] = days;
            }
            else
            {
                context.CacheVaryByRules.QueryKeys = "*";
            }

            http.Response.Headers.CacheControl = "private, no-store";
            context.EnableOutputCaching = true;
            context.AllowCacheLookup = true;
            context.AllowCacheStorage = true;
            context.AllowLocking = true;
            context.ResponseExpirationTimeSpan = TimeSpan.FromSeconds(30);
            context.CacheVaryByRules.HeaderNames = VaryByHeaders;
            context.CacheVaryByRules.VaryByValues["version"] = versions.Get(region);
            return ValueTask.CompletedTask;
        }

        public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellationToken) =>
            ValueTask.CompletedTask;

        public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellationToken)
        {
            var response = context.HttpContext.Response;
            if (response.StatusCode != StatusCodes.Status200OK || response.Headers.ContainsKey(HeaderNames.SetCookie))
            {
                context.AllowCacheStorage = false;
            }

            return ValueTask.CompletedTask;
        }

        private bool IsEligibleViewer(HttpContext http)
        {
            var authenticated = http.User.Identities.Any(identity => identity.IsAuthenticated);
            return audience switch
            {
                Audience.Guest => !authenticated && !http.Request.Headers.ContainsKey(HeaderNames.Authorization),
                Audience.Shared => authenticated || !http.Request.Headers.ContainsKey(HeaderNames.Authorization),
                Audience.PerUser => authenticated,
                Audience.Admin => authenticated && http.User.IsInRole(IdentityModuleConstants.Roles.Admin),
                _ => false
            };
        }
    }
}
